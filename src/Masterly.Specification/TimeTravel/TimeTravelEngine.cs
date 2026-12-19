using System.Diagnostics.CodeAnalysis;

namespace Masterly.Specification;

/// <summary>
/// Finds the instants at which a specification's outcome for an object changes.
/// </summary>
/// <remarks>
/// <para>
/// Every clock in the expression is replaced by an <see cref="AdjustableTimeProvider"/>, so the compiled
/// predicate can be asked "what would you say at instant t?". The window is sampled, and between two
/// samples that disagree the exact tick of the change is found by bisection.
/// </para>
/// <para>
/// Sampling alone would miss an outcome that comes and goes between two samples: a ten-minute window
/// inside a year sampled hourly. So besides the whole predicate, every comparison that reads the clock
/// is sampled and bisected on its own. Such a comparison (<c>x.Start &lt;= now</c>,
/// <c>x.End &gt; now + 5m</c>) usually changes once, so its change is found even inside a short window,
/// and the predicate is then evaluated at each of those instants. A comparison that reads the clock only through
/// comparisons inside it (<c>(x.Start &lt;= now) == (x.End &gt; now)</c>, a long Xor chain) changes only when they do,
/// so only they are sampled. A lambda inside the comparison itself
/// (<c>now &lt; x.Bookings.Max(b =&gt; b.End)</c>) does not stop it from being sampled. A comparison inside the lambda of a
/// collection method (<c>x.Bookings.Any(b =&gt; b.Start &lt;= now)</c>) is sampled once per element of the
/// object's collection: every such comparison is sampled for each of the first 64 elements. A comparison
/// there that does not read the element is sampled once, like one outside the lambda. The collection may
/// itself be built with lambdas (<c>x.Bookings.Where(...)</c>, <c>x.Rooms.SelectMany(r =&gt; r.Bookings)</c>),
/// <see cref="List{T}.Exists"/>, <see cref="List{T}.TrueForAll"/>, <see cref="Array.Exists{T}"/> and
/// <see cref="Array.TrueForAll{T}"/> count as collection methods, and under nested collection methods the
/// comparison is sampled for each of the first 64 combinations of the elements it reads. A collection that
/// itself reads the clock (<c>x.Bookings.Where(b =&gt; b.Start &lt;= now)</c>) is enumerated at both ends of the
/// window and the elements of both are sampled, so the outcome does not depend on the instant the clocks
/// were last set to; any other collection is enumerated once. When such a collection is built from another
/// one by <see cref="Enumerable"/> methods
/// that keep a subset or a reordering of their source (<c>x.Shifts.Where(s =&gt; s.Start &lt;= now).Any(...)</c>,
/// <c>x.Bookings.OrderBy(...).SkipWhile(b =&gt; b.End &lt;= now).Take(1)</c>), the first 64 elements of that
/// collection are sampled after them, so an element that enters and leaves it inside the window is not missed.
/// Both operands of <c>Concat</c> and <c>Union</c> are sampled that way, with the element that <c>Append</c>,
/// <c>Prepend</c> or <c>DefaultIfEmpty</c> adds, and <c>Select</c> and <c>SelectMany</c> are applied to it.
/// </para>
/// </remarks>
internal sealed class TimeTravelEngine<T>
{
    private const int MaxConditions = 64;
    private const long MaxSamples = 10_000_000;

    private readonly List<AdjustableTimeProvider> _providers = [];
    private readonly Func<T, bool>[] _functions;
    private readonly (Func<T, object?[], System.Collections.IEnumerable>[] Sources, Func<T, object?[], System.Collections.IEnumerable>?[] Unfiltered, bool[] Clocked, Func<T, object?[], bool>[] Conditions)[] _elementConditions;

    internal TimeTravelEngine(ISpecification<T> specification)
    {
        Expression<Func<T, bool>> expression = SpanCallNormalizer.NormalizeNullSafe(specification.ToExpression());
        Expression<Func<T, bool>> probed = ClockSubstitution.Apply(expression, CreateProbe, out ClockSubstitution substitution);

        IsTimeDependent = substitution.Found;
        DefaultProvider = substitution.FirstProvider ?? TimeProvider.System;

        ParameterExpression root = probed.Parameters[0];
        ConditionCollector collector = new(root);
        collector.Visit(probed.Body);

        // A clock-reading comparison can be as deep as the whole predicate (the count of AtLeast), so every
        // delegate is compiled on the large stack: the compiler would otherwise continue on the thread pool. It is
        // also compiled in parts when it is that large, so that calling it does not need a frame of over 1 MB.
        _functions = StackGuard.RunOnEmptyStack(static Func<T, bool>[] (s) =>
        [
            StackGuard.Compile(s.Probed),
            .. s.Collector.Conditions.Select(c => StackGuard.Compile(Expression.Lambda<Func<T, bool>>(c, s.Root)))
        ], (Probed: probed, Collector: collector, Root: root));

        ParameterExpression items = Expression.Parameter(typeof(object[]), "items");
        _elementConditions = StackGuard.RunOnEmptyStack(static s =>
            s.Collector.ElementConditions.GroupBy(c => c.Quantifiers).Select(g => (
                g.Key.Select(q => StackGuard.Compile(Expression.Lambda<Func<T, object?[], System.Collections.IEnumerable>>(
                    Expression.Convert(Bind(q.Source, g.Key, s.Items), typeof(System.Collections.IEnumerable)), s.Root, s.Items))).ToArray(),
                g.Key.Select(q => s.Collector.Unfiltered.TryGetValue(q, out Expression? all)
                    ? StackGuard.Compile(Expression.Lambda<Func<T, object?[], System.Collections.IEnumerable>>(
                        Expression.Convert(Bind(all, g.Key, s.Items), typeof(System.Collections.IEnumerable)), s.Root, s.Items))
                    : null).ToArray(),
                g.Key.Select(q => s.Collector.Clocked.Contains(q)).ToArray(),
                g.Select(c => StackGuard.Compile(Expression.Lambda<Func<T, object?[], bool>>(Bind(c.Condition, g.Key, s.Items), s.Root, s.Items))).ToArray())).ToArray(),
            (Collector: collector, Root: root, Items: items));
    }

    // Replaces the element of each enclosing collection method with its slot in `items`.
    private static Expression Bind(Expression expression, (Expression Source, ParameterExpression Element)[] quantifiers, ParameterExpression items)
    {
        for (int i = 0; i < quantifiers.Length; i++)
            expression = ExpressionParameterReplacer.Replace(expression, quantifiers[i].Element,
                Expression.Convert(Expression.ArrayIndex(items, Expression.Constant(i)), quantifiers[i].Element.Type));

        return expression;
    }

    internal bool IsTimeDependent { get; }

    internal TimeProvider DefaultProvider { get; }

    internal SpecificationTimeline Timeline(T obj, DateTimeOffset from, DateTimeOffset to, TimeSpan? resolution)
    {
        long start = from.UtcTicks;
        long end = to.UtcTicks;
        bool initial = Probe(_functions[0], obj, start);

        List<TimelineInterval> intervals = [];
        long intervalStart = start;
        bool state = initial;

        foreach ((long at, bool satisfied) in Scan(obj, start, end, Samples(end - start, resolution), firstOnly: false))
        {
            intervals.Add(new TimelineInterval(Instant(intervalStart, from), Instant(at, from), state));
            intervalStart = at;
            state = satisfied;
        }

        intervals.Add(new TimelineInterval(Instant(intervalStart, from), to, state));
        return new SpecificationTimeline(from, to, intervals);
    }

    internal TimeChange? NextChange(T obj, DateTimeOffset from, TimeSpan within)
    {
        long start = from.UtcTicks;
        long end = from.Add(within).UtcTicks;

        foreach ((long at, bool satisfied) in Scan(obj, start, end, Samples(end - start, null), firstOnly: true))
            return new TimeChange(Instant(at, from), satisfied);

        return null;
    }

    private List<(long At, bool Satisfied)> Scan(T obj, long start, long end, long samples, bool firstOnly)
    {
        List<(long At, bool Satisfied)> changes = [];
        if (!IsTimeDependent)
            return changes;

        Func<T, bool>[] functions = Functions(obj, [start, end]);
        bool[] previous = new bool[functions.Length];
        for (int f = 0; f < functions.Length; f++)
            previous[f] = Probe(functions[f], obj, start);

        bool state = previous[0];
        long previousPoint = start;

        for (long i = 1; i <= samples; i++)
        {
            long point = i == samples ? end : start + (long)((Int128)(end - start) * i / samples);
            List<long>? candidates = null;

            for (int f = 0; f < functions.Length; f++)
            {
                bool current = Probe(functions[f], obj, point);
                if (current == previous[f])
                    continue;

                (candidates ??= []).Add(Bisect(functions[f], obj, previousPoint, point, previous[f]));
                previous[f] = current;
            }

            if (candidates is not null)
            {
                candidates.Sort();

                foreach (long candidate in candidates.Distinct())
                {
                    if (candidate >= end)
                        continue;

                    bool satisfied = Probe(functions[0], obj, candidate);
                    if (satisfied == state)
                        continue;

                    changes.Add((candidate, satisfied));
                    state = satisfied;

                    if (firstOnly)
                        return changes;
                }
            }

            previousPoint = point;
        }

        return changes;
    }

    // The whole predicate and the clock comparisons, plus every comparison under a collection method once
    // for each of the first MaxConditions combinations of elements of the object's nested collections. A
    // collection that reads the clock is enumerated at each of the instants and its elements are united.
    private Func<T, bool>[] Functions(T obj, long[] instants)
    {
        List<Func<T, bool>> functions = [.. _functions];

        foreach ((Func<T, object?[], System.Collections.IEnumerable>[] sources, Func<T, object?[], System.Collections.IEnumerable>?[] unfiltered, bool[] clocked, Func<T, object?[], bool>[] conditions) in _elementConditions)
            foreach (object?[] elements in Combinations(obj, sources, unfiltered, clocked, [], instants).Take(MaxConditions))
                foreach (Func<T, object?[], bool> condition in conditions)
                    functions.Add(t => condition(t, elements));

        return [.. functions];
    }

    // Each combination of one element per nested collection, outermost first.
    private IEnumerable<object?[]> Combinations(T obj, Func<T, object?[], System.Collections.IEnumerable>[] sources,
        Func<T, object?[], System.Collections.IEnumerable>?[] unfiltered, bool[] clocked, object?[] outer, long[] instants)
    {
        if (outer.Length == sources.Length)
        {
            yield return outer;
            yield break;
        }

        List<object?> elements = [];
        // A collection that does not read the clock is the same at every instant, and is read once.
        foreach (long instant in clocked[outer.Length] ? instants : instants[..1])
        {
            DateTimeOffset at = new(instant, TimeSpan.Zero);
            foreach (AdjustableTimeProvider provider in _providers)
                provider.Instant = at;

            try
            {
                elements.AddRange(sources[outer.Length](obj, outer).Cast<object?>().Take(MaxConditions));
            }
            catch (Exception)
            {
                // A collection that cannot be read at this instant has no elements to sample there.
            }
        }

        // Then the collection a clock-reading source is built from, for the elements it has only inside the window.
        if (unfiltered[outer.Length] is { } all)
        {
            try
            {
                elements.AddRange(all(obj, outer).Cast<object?>().Take(MaxConditions));
            }
            catch (Exception)
            {
                // A collection that cannot be read has no elements to sample.
            }
        }

        foreach (object? element in elements.Distinct(new ElementComparer()).Take(MaxConditions))
            foreach (object?[] combination in Combinations(obj, sources, unfiltered, clocked, [.. outer, element], instants))
                yield return combination;
    }

    // The first tick at which the function no longer returns its value at `low`.
    private long Bisect(Func<T, bool> function, T obj, long low, long high, bool lowValue)
    {
        while (high - low > 1)
        {
            long middle = low + (high - low) / 2;

            if (Probe(function, obj, middle) == lowValue)
                low = middle;
            else
                high = middle;
        }

        return high;
    }

    private bool Probe(Func<T, bool> function, T obj, long ticks)
    {
        DateTimeOffset instant = new(ticks, TimeSpan.Zero);
        foreach (AdjustableTimeProvider provider in _providers)
            provider.Instant = instant;

        try
        {
            return function(obj);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private TimeProvider CreateProbe(TimeProvider original)
    {
        AdjustableTimeProvider provider = new(default, original.LocalTimeZone);
        _providers.Add(provider);
        return provider;
    }

    // By default about one sample an hour, at least 1024 and at most 65536 over the whole window.
    private static long Samples(long span, TimeSpan? resolution)
    {
        long samples = resolution is { } step
            ? (span + step.Ticks - 1) / step.Ticks
            : Math.Clamp(span / TimeSpan.TicksPerHour, 1024, 65536);

        return Math.Clamp(Math.Min(samples, span), 1, MaxSamples);
    }

    private static DateTimeOffset Instant(long utcTicks, DateTimeOffset reference) =>
        new DateTimeOffset(utcTicks, TimeSpan.Zero).ToOffset(reference.Offset);

    // An element read at several instants is sampled once, but two objects that only compare equal
    // (entities equal by an unsaved identifier) are both sampled. Values and strings are boxed anew on
    // every read, so they are compared by value.
    private sealed class ElementComparer : IEqualityComparer<object?>
    {
        public new bool Equals(object? x, object? y) => x is ValueType or string ? object.Equals(x, y) : ReferenceEquals(x, y);

        public int GetHashCode(object? obj) => obj is ValueType or string ? obj.GetHashCode() : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj!);
    }

    /// <summary>
    /// Collects the comparisons and boolean calls that read a clock and depend on nothing but the
    /// parameter, so each can be evaluated alone.
    /// </summary>
    private sealed class ConditionCollector(ParameterExpression root) : ExpressionVisitor
    {
        // The enclosing collection methods: entry k holds the first k + 1 of them, outermost first.
        private readonly List<(Expression Source, ParameterExpression Element)[]> _quantifiers = [];

        // The comparisons and boolean calls already considered that read no other parameter, with the enclosing
        // collection methods they were considered under and the innermost element they read. Every clock read in
        // one of them is in a collected condition, so a walk under the same collection methods stops there.
        private readonly Dictionary<Expression, ((Expression Source, ParameterExpression Element)[] Enclosing, int Deepest)> _settled = [];

        internal List<Expression> Conditions { get; } = [];

        // For a collection method whose source reads the clock, the collection that source is built from,
        // keyed by source and element because one predicate lambda can serve several collections.
        internal Dictionary<(Expression Source, ParameterExpression Element), Expression> Unfiltered { get; } = [];

        // The source and element of each collection method whose source reads the clock.
        internal HashSet<(Expression Source, ParameterExpression Element)> Clocked { get; } = [];

        internal List<((Expression Source, ParameterExpression Element)[] Quantifiers, Expression Condition)> ElementConditions { get; } = [];

        private (Expression Source, ParameterExpression Element)[] Enclosing => _quantifiers.Count > 0 ? _quantifiers[^1] : [];

        // A long chain is walked on StackGuard's large-stack thread once the caller's stack runs low.
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node) =>
            StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

        // A node is considered after the nodes beneath it, so that its walk can stop at those already considered.
        protected override Expression VisitBinary(BinaryExpression node)
        {
            Expression visited = base.VisitBinary(node);

            if (ExpressionFormatter.IsComparison(node.NodeType))
                Consider(node);

            return visited;
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // A collection method over a collection read from the parameter, the enclosing elements and its
            // own lambdas: the comparisons in its lambda are collected with the lambda's parameter standing
            // for one element.
            Type? declaringType = node.Method.DeclaringType;
            IReadOnlyList<Expression> arguments = node.Object is null ? node.Arguments : [node.Object, .. node.Arguments];

            if ((declaringType == typeof(Enumerable)
                    || (node.Method.Name is nameof(Array.Exists) or nameof(Array.TrueForAll)
                        && (declaringType == typeof(Array) || declaringType is { IsGenericType: true } && declaringType.GetGenericTypeDefinition() == typeof(List<>))))
                && arguments is [Expression source, LambdaExpression { Parameters: [ParameterExpression element] } lambda, ..])
            {
                (Expression Source, ParameterExpression Element)[] outer = Enclosing;
                Inspector inspector = new(root, outer, null);
                inspector.Visit(source);

                if (!inspector.ReadsOtherParameter)
                {
                    Visit(source);
                    FindUnfiltered(source, element, outer);
                    _quantifiers.Add([.. outer, (source, element)]);
                    Visit(lambda.Body);
                    _quantifiers.RemoveAt(_quantifiers.Count - 1);

                    if (node.Type == typeof(bool))
                        Consider(node);

                    return node;
                }
            }

            Expression visited = base.VisitMethodCall(node);

            if (node.Type == typeof(bool))
                Consider(node);

            return visited;
        }

        private void FindUnfiltered(Expression source, ParameterExpression element, (Expression Source, ParameterExpression Element)[] outer)
        {
            if (ReadsClock(source, outer))
                Clocked.Add((source, element));

            Expression unfiltered = Unfilter(source, outer);
            if (unfiltered != source)
                Unfiltered[(source, element)] = unfiltered;
        }

        // A collection holding every element the source can have while it reads the clock: the Enumerable calls
        // that keep a subset or a reordering of their first argument are peeled off, the operands of Concat and
        // Union are both kept, the element Append, Prepend or DefaultIfEmpty adds is kept, and Select and
        // SelectMany are applied to their peeled source, SelectMany with its collection selector unfiltered too.
        // Any other call is kept as it is.
        private Expression Unfilter(Expression current, (Expression Source, ParameterExpression Element)[] outer)
        {
            if (!ReadsClock(current, outer)
                || current is not MethodCallExpression { Arguments: [Expression inner, ..] arguments } call
                || call.Method.DeclaringType != typeof(Enumerable))
                return current;

            string name = call.Method.Name;

            if (name is "Where" or "Reverse" or "ToList" or "ToArray" || name.StartsWith("Order") || name.StartsWith("ThenBy")
                || name.StartsWith("Skip") || name.StartsWith("Take") || name.StartsWith("Distinct") || name.StartsWith("Except") || name.StartsWith("Intersect"))
                return Unfilter(inner, outer);

            if (name is "Concat" or "Union")
                return Expression.Call(typeof(Enumerable), nameof(Enumerable.Concat), [call.Method.GetGenericArguments()[0]], Unfilter(inner, outer), Unfilter(arguments[1], outer));

            if (name is "Append" or "Prepend" or "DefaultIfEmpty")
                return Expression.Call(typeof(Enumerable), nameof(Enumerable.Append), [call.Method.GetGenericArguments()[0]], Unfilter(inner, outer),
                    arguments.Count > 1 ? arguments[1] : Expression.Default(call.Method.GetGenericArguments()[0]));

            // The selector runs on elements the peeled filter excluded, and one it cannot read (a null
            // collection the filter guarded against) contributes nothing instead of ending the enumeration.
            if (name is "SelectMany" && arguments[1] is LambdaExpression selector)
            {
                Type item = call.Method.GetGenericArguments()[1];
                // r => (IEnumerable<Shift>)r.Bookings.Where(...).ToList(): the filter is beneath the cast.
                Expression body = selector.Body is UnaryExpression { NodeType: ExpressionType.Convert, Method: null } cast
                    ? cast.Update(Unfilter(cast.Operand, outer))
                    : Unfilter(selector.Body, outer);
                Expression guarded = Expression.TryCatch(
                    Expression.Call(typeof(Enumerable), nameof(Enumerable.ToArray), [item], body),
                    Expression.Catch(typeof(Exception), Expression.Call(typeof(Array), nameof(Array.Empty), [item])));
                return call.Update(null, [Unfilter(inner, outer), Expression.Lambda(selector.Type, guarded, selector.Parameters), .. arguments.Skip(2)]);
            }

            // Likewise a projection the filter guarded (s => s.Task!.Value): it becomes a SelectMany of one
            // element, and an element it cannot read is skipped.
            if (name is "Select" && arguments[1] is LambdaExpression projection)
            {
                Expression peeled = Unfilter(inner, outer);
                if (peeled == inner)
                    return current;

                Type[] types = call.Method.GetGenericArguments();
                Expression single = Expression.TryCatch(
                    Expression.NewArrayInit(types[1], projection.Body),
                    Expression.Catch(typeof(Exception), Expression.Call(typeof(Array), nameof(Array.Empty), [types[1]])));
                return Expression.Call(typeof(Enumerable), nameof(Enumerable.SelectMany), types, peeled, Expression.Lambda(single, projection.Parameters));
            }

            if (name is "Select" or "SelectMany")
                return call.Update(null, [Unfilter(inner, outer), .. arguments.Skip(1)]);

            return current;
        }

        private bool ReadsClock(Expression expression, (Expression Source, ParameterExpression Element)[] outer)
        {
            Inspector inspector = new(root, outer, null);
            inspector.Visit(expression);
            return inspector.ReadsClock;
        }

        // A node whose every clock read is inside conditions already collected changes only when one of them
        // does, and those are sampled on their own: it is not collected again. A nest of comparisons (a long Xor
        // chain) is then one condition, not one per level each holding all the levels below it.
        private void Consider(Expression node)
        {
            (Expression Source, ParameterExpression Element)[] enclosing = Enclosing;
            Inspector inspector = new(root, enclosing, _settled);
            inspector.Visit(node);

            if (inspector.ReadsOtherParameter)
                return;

            if (inspector.ReadsClock)
            {
                if (inspector.DeepestElement >= 0)
                    ElementConditions.Add((_quantifiers[inspector.DeepestElement], node));
                else
                    Conditions.Add(node);
            }

            _settled[node] = (enclosing, inspector.DeepestElement);
        }
    }

    // With `settled`, a node the collector settled under the same collection methods is not walked again: its
    // clock reads are in collected conditions and do not count, and only the innermost element it reads does.
    private sealed class Inspector(ParameterExpression root, (Expression Source, ParameterExpression Element)[] quantifiers,
        Dictionary<Expression, ((Expression Source, ParameterExpression Element)[] Enclosing, int Deepest)>? settled) : ExpressionVisitor
    {
        private readonly HashSet<ParameterExpression> _bound = [];

        internal bool ReadsClock { get; private set; }

        internal bool ReadsOtherParameter { get; private set; }

        // The index of the innermost enclosing element read, or -1.
        internal int DeepestElement { get; private set; } = -1;

        // A long chain is walked on StackGuard's large-stack thread once the caller's stack runs low.
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (node is not null && settled is not null && settled.TryGetValue(node, out ((Expression Source, ParameterExpression Element)[] Enclosing, int Deepest) found)
                && found.Enclosing == quantifiers)
            {
                DeepestElement = Math.Max(DeepestElement, found.Deepest);
                return node;
            }

            return StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);
        }

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            _bound.UnionWith(node.Parameters);
            return base.VisitLambda(node);
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            ReadsClock |= node.Value is TemporalClock;
            return node;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            int level = Array.FindLastIndex(quantifiers, q => q.Element == node);
            DeepestElement = Math.Max(DeepestElement, level);
            ReadsOtherParameter |= node != root && level < 0 && !_bound.Contains(node);
            return node;
        }
    }
}
