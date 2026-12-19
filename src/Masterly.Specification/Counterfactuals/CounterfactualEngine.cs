using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Searches for the smallest sets of member changes that make a specification hold for an object.
/// </summary>
/// <remarks>
/// <para>
/// The specification's expression is compiled once into a function that takes, besides the object, an
/// array of replacement values and an array of flags: every member path the expression reads, such as
/// <c>x.Address.City</c>, becomes <c>flags[i] ? (TMember)values[i] : x.Address.City</c>. A candidate
/// change is therefore checked against the real expression, opaque method calls included, without
/// copying or mutating the object.
/// </para>
/// <para>
/// The values tried for a member come from the specification itself: every constant it compares the
/// member with, the adjacent values on either side of that constant, the current value of every other
/// member it is compared with and the values tried for that member, both booleans, every value of an enum, and an example value for "not
/// null". Values travel along a chain of compared members one member further for every change allowed
/// beyond one. Combinations are tried by increasing size, and a combination that contains a smaller one
/// already known to work is skipped, so every reported alternative is minimal.
/// </para>
/// </remarks>
internal sealed class CounterfactualEngine<T>
{
    private const long EvaluationBudget = 2_000_000;
    private const int MaxChoicesPerMember = 48;
    private const int MaxSequenceItems = 32;

    private readonly CounterfactualOptions<T> _options;
    private readonly MemberPath[] _paths;
    private readonly Func<T, object?[], bool[], bool> _evaluate;
    private readonly Leaf[] _leaves;

    internal CounterfactualEngine(ISpecification<T> specification, CounterfactualOptions<T> options)
    {
        _options = options;

        // Every clock is pinned for the whole search, so the candidates taken from it and the check share one "now".
        Expression<Func<T, bool>> expression = ClockSubstitution.Apply(
            SpanCallNormalizer.NormalizeNullSafe(specification.ToExpression()),
            static p => new AdjustableTimeProvider(p.GetUtcNow(), p.LocalTimeZone),
            out _);
        Expression<Func<T, bool>> inlined = StackGuard.RunOnEmptyStack(CapturedValueInliner.Inline, expression);

        // Collecting the paths compiles closed operands (r.Id == 0 + 0 + ... + 0) and peer conversions, which can
        // be as deep as the predicate, so it runs on the large stack: the compiler would otherwise continue on the pool.
        PathCollector collector = new(inlined.Parameters[0], options.Considered);
        StackGuard.RunOnEmptyStack(static s => s.collector.Visit(s.Body), (collector, inlined.Body));
        _paths = [.. collector.Paths];

        foreach (MemberPath path in _paths)
            path.Complete();

        Dictionary<string, int> index = _paths.ToDictionary(static p => p.Key, static p => p.Index);
        ParameterExpression values = Expression.Parameter(typeof(object[]), "values");
        ParameterExpression overrides = Expression.Parameter(typeof(bool[]), "overrides");

        _evaluate = StackGuard.RunOnEmptyStack(static s => StackGuard.Compile(Substitute(s.expression, s.index, s.values, s.overrides)),
            (expression, index, values, overrides));

        // A leaf can be as deep as the whole predicate (a class-based rule over AtLeast), so the leaves are built
        // on the large stack too: the compiler and interpreter would otherwise continue on the thread pool.
        _leaves = StackGuard.RunOnEmptyStack(static s => Leaves(s.specification, s.index, s.values, s.overrides),
            (specification, index, values, overrides));
    }

    private static Leaf[] Leaves(
        ISpecification<T> specification, Dictionary<string, int> index, ParameterExpression values, ParameterExpression overrides)
    {
        List<Leaf> leaves = [];
        foreach (SpecificationNode node in SpecificationTreeBuilder.Build(specification).Leaves())
        {
            if (node.Condition is not { Parameters: [{ } parameter] } condition || parameter.Type != typeof(T))
                continue;

            // A leaf is evaluated a few times per alternative, so it is interpreted rather than compiled,
            // unless it still holds a span the interpreter cannot (IndexOf, ContainsAny, ...).
            LambdaExpression normalized = SpanCallNormalizer.NormalizeNullSafe((Expression<Func<T, bool>>)condition);
            Expression<Func<T, object?[], bool[], bool>> substituted = Substitute(normalized, index, values, overrides);
            leaves.Add(new Leaf(node.Label, SpanCallNormalizer.ProducesRefStruct(substituted)
                ? StackGuard.Compile(substituted)
                : StackGuard.Interpret(substituted)));
        }

        return [.. leaves];
    }

    internal CounterfactualResult Solve(T obj)
    {
        int count = _paths.Length;
        object?[] current = new object?[count];
        object?[] values = new object?[count];
        bool[] overrides = new bool[count];

        for (int i = 0; i < count; i++)
            current[i] = CounterfactualMembers.Read(_paths[i].Members, obj);

        if (Evaluate(_evaluate, obj, values, overrides))
            return new CounterfactualResult(true, [], true, _options.MaxChanges);

        Choice[][] choices = new Choice[count][];
        List<int> changeable = [];
        bool cut = false;

        // x.A > x.B && x.B > x.C >= 10: each change allowed beyond one carries the values tried for a member
        // one peer further, so x.A can follow x.B to where x.C's bound takes it. A value is never carried
        // straight back to the peer it came from.
        Dictionary<(int Path, int Toward), Choice[]>? reached = null;
        for (int hop = 1; hop < _options.MaxChanges; hop++)
        {
            Dictionary<(int Path, int Toward), Choice[]> next = [];
            foreach (MemberPath path in _paths)
            {
                foreach (MemberPath toward in path.Peers)
                {
                    next[(path.Index, toward.Index)] = Choices(path, current, reached, toward, out bool hopCut);
                    cut |= hopCut;
                }
            }

            reached = next;
        }

        for (int i = 0; i < count; i++)
        {
            choices[i] = Choices(_paths[i], current, reached, null, out bool pathCut);
            cut |= pathCut;
            if (choices[i].Length > 0)
                changeable.Add(i);
        }

        List<Found> found = [];
        bool exhaustive = Search(obj, changeable, choices, values, overrides, found) && !cut;

        bool[] before = new bool[_leaves.Length];
        for (int i = 0; i < _leaves.Length; i++)
            before[i] = Evaluate(_leaves[i].Evaluate, obj, values, overrides);

        List<Counterfactual> alternatives = found
            .OrderBy(static f => f.Paths.Length)
            .ThenBy(static f => f.Cost)
            .Select(f => Describe(obj, f, current, choices, values, overrides, before))
            .ToList();

        return new CounterfactualResult(false, alternatives, exhaustive, _options.MaxChanges);
    }

    private Choice[] Choices(
        MemberPath path, object?[] current, Dictionary<(int Path, int Toward), Choice[]>? reached, MemberPath? toward, out bool cut)
    {
        cut = false;
        if (_options.Frozen.Contains(path.Key))
            return [];

        List<(object? Value, bool IsExample)> raw = [.. path.Candidates];

        if (_options.Considered.TryGetValue(path.Key, out List<object?>? considered))
            raw.AddRange(considered.Select(static v => (v, false)));

        List<object?> others = [];
        List<object?> carried = [];

        // x.Spent <= x.Budget: either side can move to the other's current value, or just past it.
        foreach (MemberPath peer in path.Peers)
        {
            if (peer == toward)
                continue;

            int firstOther = others.Count;
            int firstCarriedOther = carried.Count;

            // x.Tier.MinSpend <= x.Spend: the peer as it reads now, and as it would read under each value
            // tried for x.Tier, since a path is never changed together with its own parent.
            others.Add(current[peer.Index]);

            // x.A > x.B && x.B >= 10: both may move, so x.A is also offered the values tried for x.B.
            if (!_options.Frozen.Contains(peer.Key))
            {
                others.AddRange(peer.Candidates.Select(static c => c.Value));
                if (_options.Considered.TryGetValue(peer.Key, out List<object?>? peerConsidered))
                    others.AddRange(peerConsidered);
                if (reached is not null)
                    carried.AddRange(reached[(peer.Index, path.Index)].Select(static c => c.Value));
            }

            foreach (MemberPath parent in _paths.Where(p => peer.Key.StartsWith(p.Key + ".", StringComparison.Ordinal)))
            {
                others.AddRange(parent.Candidates.Select(c => CounterfactualMembers.Read(peer.Members[parent.Members.Length..], c.Value)));
                if (!_options.Frozen.Contains(parent.Key) && _options.Considered.TryGetValue(parent.Key, out List<object?>? parentConsidered))
                    others.AddRange(parentConsidered.Select(v => CounterfactualMembers.Read(peer.Members[parent.Members.Length..], v)));
            }

            // x.Big > x.Small reads x.Small through a conversion to Int128: the peer's values go through it too.
            if (path.PeerConversions.TryGetValue(peer, out Func<object, object?>? convert))
            {
                for (int i = firstOther; i < others.Count; i++)
                    others[i] = Through(convert, others[i], path.Type);
                for (int i = firstCarriedOther; i < carried.Count; i++)
                    carried[i] = Through(convert, carried[i], path.Type);
            }
        }

        foreach (object? value in others)
            AddNear(value);

        // Values carried along a chain come last, so when there are too many choices they are the ones dropped.
        int direct = raw.Count;
        foreach (object? value in carried)
            AddNear(value);

        object? now = current[path.Index];
        int direction = _options.Directions.GetValueOrDefault(path.Key);
        List<(object? Value, bool IsExample)> kept = [];
        int firstCarried = int.MaxValue;

        for (int r = 0; r < raw.Count; r++)
        {
            if (r == direct)
                firstCarried = kept.Count;

            (object? Value, bool IsExample) candidate = raw[r];
            if (Equals(candidate.Value, now) || kept.Exists(k => Equals(k.Value, candidate.Value)))
                continue;

            if (direction != 0 && !Moves(now, candidate.Value, direction))
                continue;

            kept.Add(candidate);
        }

        // Numeric changes are scored by how far they move, relative to the farthest candidate, so the
        // closest boundary wins; any other change costs a full unit.
        bool numeric = CounterfactualValues.TryToNumber(now, out double origin);
        double[] distances = new double[kept.Count];
        double range = 0;

        for (int i = 0; i < kept.Count; i++)
        {
            distances[i] = numeric && CounterfactualValues.TryToNumber(kept[i].Value, out double number)
                ? Math.Abs(number - origin)
                : double.NaN;

            if (!double.IsNaN(distances[i]))
                range = Math.Max(range, distances[i]);
        }

        cut = path.Truncated || kept.Count > MaxChoicesPerMember;
        return kept
            .Select((c, i) => (Carried: i >= firstCarried, Choice: new Choice(c.Value, c.IsExample, double.IsNaN(distances[i]) || range == 0 ? 1 : distances[i] / range)))
            .OrderBy(static c => c.Carried)
            .ThenBy(static c => c.Choice.Distance)
            .ThenBy(static c => c.Choice.IsExample)
            .Take(MaxChoicesPerMember)
            .Select(static c => c.Choice)
            .OrderBy(static c => c.Distance)
            .ThenBy(static c => c.IsExample)
            .ToArray();

        void AddNear(object? value)
        {
            if (value is not { } other)
                return;

            foreach (object converted in CounterfactualValues.ConvertTo(other, path.Type))
            {
                raw.Add((converted, false));
                if (CounterfactualValues.TryStep(converted, -1, out object? below))
                    raw.Add((below, false));
                if (CounterfactualValues.TryStep(converted, 1, out object? above))
                    raw.Add((above, false));
            }
        }
    }

    private bool Search(T obj, List<int> changeable, Choice[][] choices, object?[] values, bool[] overrides, List<Found> found)
    {
        long evaluations = 0;
        int largest = Math.Min(_options.MaxChanges, changeable.Count);

        for (int size = 1; size <= largest; size++)
        {
            int[] combination = [.. Enumerable.Range(0, size)];

            do
            {
                int[] paths = [.. combination.Select(c => changeable[c])];

                // A path is never changed together with its own parent: the parent's new value would
                // carry the child, and the child's change would rewrite an object shared with others.
                bool nested = paths.Any(a => paths.Any(b => _paths[a].Key.StartsWith(_paths[b].Key + ".", StringComparison.Ordinal)));

                if (!nested && !found.Exists(f => f.Paths.All(paths.Contains)))
                {
                    Found? best = TryCombination(obj, paths, choices, values, overrides, ref evaluations);
                    if (best is not null)
                        found.Add(best);

                    if (evaluations > EvaluationBudget)
                        return false;
                }
            }
            while (NextCombination(combination, changeable.Count));
        }

        return true;
    }

    private static object? Through(Func<object, object?> convert, object? value, Type type)
    {
        if (value is null)
            return null;

        try
        {
            // (int)x.Ordered >= (int)x.Minimum converts both sides: an int is no value for x.Ordered, x.Minimum's own value is.
            return convert(value) is { } converted && CounterfactualValues.ConvertTo(converted, type).Count > 0 ? converted : value;
        }
        catch (Exception)
        {
            // A checked conversion that overflows: the value is offered as it is, as it was before.
            return value;
        }
    }

    private Found? TryCombination(T obj, int[] paths, Choice[][] choices, object?[] values, bool[] overrides, ref long evaluations)
    {
        int[] picks = new int[paths.Length];
        Found? best = null;

        foreach (int path in paths)
            overrides[path] = true;

        try
        {
            while (true)
            {
                double cost = 0;
                for (int i = 0; i < paths.Length; i++)
                {
                    Choice choice = choices[paths[i]][picks[i]];
                    values[paths[i]] = choice.Value;
                    cost += choice.Distance;
                }

                if (best is null || cost < best.Cost)
                {
                    if (++evaluations > EvaluationBudget)
                        return best;

                    if (Evaluate(_evaluate, obj, values, overrides))
                        best = new Found(paths, [.. picks], cost);
                }

                int position = paths.Length - 1;
                while (position >= 0 && ++picks[position] == choices[paths[position]].Length)
                {
                    picks[position] = 0;
                    position--;
                }

                if (position < 0)
                    return best;
            }
        }
        finally
        {
            foreach (int path in paths)
            {
                overrides[path] = false;
                values[path] = null;
            }
        }
    }

    private Counterfactual Describe(T obj, Found found, object?[] current, Choice[][] choices, object?[] values, bool[] overrides, bool[] before)
    {
        List<MemberChange> changes = [];

        for (int i = 0; i < found.Paths.Length; i++)
        {
            int path = found.Paths[i];
            Choice choice = choices[path][found.Picks[i]];
            overrides[path] = true;
            values[path] = choice.Value;
            changes.Add(new MemberChange(_paths[path].Key, current[path], choice.Value, choice.IsExample));
        }

        List<string> satisfies = [];
        List<string> breaks = [];

        for (int i = 0; i < _leaves.Length; i++)
        {
            bool after = Evaluate(_leaves[i].Evaluate, obj, values, overrides);
            List<string> target = after ? satisfies : breaks;

            if (after != before[i] && !target.Contains(_leaves[i].Label))
                target.Add(_leaves[i].Label);
        }

        foreach (int path in found.Paths)
        {
            overrides[path] = false;
            values[path] = null;
        }

        return new Counterfactual(changes, satisfies, breaks);
    }

    private static Expression<Func<T, object?[], bool[], bool>> Substitute(
        LambdaExpression lambda, Dictionary<string, int> index, ParameterExpression values, ParameterExpression overrides)
    {
        ParameterExpression root = lambda.Parameters[0];
        Expression body = new PathSubstitution(root, index, values, overrides).Visit(lambda.Body);
        return Expression.Lambda<Func<T, object?[], bool[], bool>>(body, root, values, overrides);
    }

    // The search is an analysis: a candidate that makes the expression throw (a null where a member is
    // dereferenced, a failed cast) simply does not achieve the outcome.
    private static bool Evaluate(Func<T, object?[], bool[], bool> function, T obj, object?[] values, bool[] overrides)
    {
        try
        {
            return function(obj, values, overrides);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool Moves(object? from, object? to, int direction)
    {
        if (to is null)
            return false;

        if (from is null)
            return true;

        try
        {
            return Math.Sign(Comparer.Default.Compare(to, from)) == direction;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool NextCombination(int[] combination, int count)
    {
        int size = combination.Length;
        int i = size - 1;

        while (i >= 0 && combination[i] == count - size + i)
            i--;

        if (i < 0)
            return false;

        combination[i]++;
        for (int j = i + 1; j < size; j++)
            combination[j] = combination[j - 1] + 1;

        return true;
    }

    private readonly record struct Choice(object? Value, bool IsExample, double Distance);

    private sealed record Found(int[] Paths, int[] Picks, double Cost);

    private sealed record Leaf(string Label, Func<T, object?[], bool[], bool> Evaluate);

    private sealed class MemberPath(int index, string key, MemberInfo[] members, Type type)
    {
        internal int Index { get; } = index;

        internal string Key { get; } = key;

        internal MemberInfo[] Members { get; } = members;

        internal Type Type { get; } = type;

        internal List<(object? Value, bool IsExample)> Candidates { get; } = [];

        internal HashSet<MemberPath> Peers { get; } = [];

        internal Dictionary<MemberPath, Func<object, object?>> PeerConversions { get; } = [];

        internal bool Truncated { get; private set; }

        internal void AddConstant(object? value, bool fromSequence = false)
        {
            if (value is null)
            {
                if (CounterfactualValues.CanBeNull(Type))
                    Add(null, false);
                return;
            }

            // allowed.Contains(x.Country): each element of the collection is a candidate.
            if (!fromSequence && value is IEnumerable sequence and not string && !Type.IsInstanceOfType(value))
            {
                List<object?> items = [.. sequence.Cast<object?>().Take(MaxSequenceItems + 1)];
                Truncated |= items.Count > MaxSequenceItems;

                foreach (object? item in items.Take(MaxSequenceItems))
                    AddConstant(item, fromSequence: true);
                return;
            }

            foreach (object converted in CounterfactualValues.ConvertTo(value, Type))
            {
                Add(converted, false);
                if (CounterfactualValues.TryStep(converted, -1, out object? below))
                    Add(below, false);
                if (CounterfactualValues.TryStep(converted, 1, out object? above))
                    Add(above, false);
            }
        }

        internal void Complete()
        {
            foreach (object standIn in CounterfactualValues.StandIns(Type))
                Add(standIn, false);

            // "Any value other than null", or any other string: stood for by one example value.
            object? example = CounterfactualValues.Example(Type);
            if (example is not null && (example is string || !Candidates.Exists(static c => c.Value is not null)))
                Add(example, true);
        }

        private void Add(object? value, bool isExample)
        {
            if (!Candidates.Exists(c => Equals(c.Value, value)))
                Candidates.Add((value, isExample));
        }
    }

    private sealed class PathCollector(ParameterExpression root, Dictionary<string, List<object?>> considered) : ExpressionVisitor
    {
        private readonly Dictionary<string, MemberPath> _byKey = [];

        internal List<MemberPath> Paths { get; } = [];

        // A long chain is walked on StackGuard's large-stack thread once the caller's stack runs low.
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node) =>
            StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

        protected override Expression VisitMember(MemberExpression node)
        {
            if (Find(node) is null)
                return base.VisitMember(node);

            // x.Tier.MaxSpend with values considered for x.Tier: the parent is a member the search may change too.
            for (Expression? parent = node.Expression; parent is MemberExpression member; parent = member.Expression)
            {
                if (CounterfactualMembers.TryGetPath(member, root, out string? key, out _) && considered.ContainsKey(key))
                    Find(member);
            }

            return node;
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            if (ExpressionFormatter.IsComparison(node.NodeType))
                Relate(node.Left, node.Right);

            return base.VisitBinary(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            // Equals, StartsWith, Contains, CompareTo, string.Compare, Enumerable.Contains, ...:
            // whatever a member is passed alongside is a value worth trying for it.
            List<Expression> operands = [.. node.Arguments];
            if (node.Object is not null)
                operands.Insert(0, node.Object);

            for (int i = 0; i < operands.Count; i++)
            {
                for (int j = i + 1; j < operands.Count; j++)
                    Relate(operands[i], operands[j]);
            }

            return base.VisitMethodCall(node);
        }

        private void Relate(Expression left, Expression right)
        {
            MemberPath? first = Find(left);
            MemberPath? second = Find(right);

            if (first is not null && second is not null)
            {
                if (first != second)
                {
                    first.Peers.Add(second);
                    second.Peers.Add(first);
                    AddConversion(first, second, right);
                    AddConversion(second, first, left);
                }
            }
            else if (first is not null && TryEvaluateClosed(right, out object? value))
            {
                first.AddConstant(value);
            }
            else if (second is not null && TryEvaluateClosed(left, out object? other))
            {
                second.AddConstant(other);
            }
        }

        // x.Big > x.Small compares Convert(x.Small, Int128): a value of x.Small is converted by that same node.
        // A conversion to a span (ArraySegment<int> to ReadOnlySpan<int>) cannot be boxed, so the peer's
        // values are offered as they are.
        private static void AddConversion(MemberPath path, MemberPath peer, Expression side)
        {
            if (side is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } || side.Type.IsByRefLike
                || path.PeerConversions.ContainsKey(peer))
                return;

            ParameterExpression value = Expression.Parameter(typeof(object), "value");
            Expression<Func<object, object?>> conversion = Expression.Lambda<Func<object, object?>>(
                Expression.Convert(Rebuild(side, value), typeof(object)), value);

            path.PeerConversions[peer] = StackGuard.Interpret(conversion);
        }

        // A chain of conversions continues on the large stack once the current one runs low.
        private static Expression Rebuild(Expression node, ParameterExpression value) =>
            !StackGuard.HasSufficientStack() ? StackGuard.RunOnEmptyStack(static s => Rebuild(s.node, s.value), (node, value))
            : node is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } conversion
                ? Expression.MakeUnary(conversion.NodeType, Rebuild(conversion.Operand, value), conversion.Type, conversion.Method)
                : Expression.Convert(value, node.Type);

        private MemberPath? Find(Expression expression)
        {
            Expression stripped = CounterfactualMembers.Strip(expression);

            if (!CounterfactualMembers.TryGetPath(stripped, root, out string? key, out MemberInfo[]? members))
                return null;

            if (!_byKey.TryGetValue(key, out MemberPath? path))
            {
                path = new MemberPath(Paths.Count, key, members, stripped.Type);
                _byKey[key] = path;
                Paths.Add(path);
            }

            return path;
        }

        private static bool TryEvaluateClosed(Expression expression, out object? value)
        {
            // Conversions are kept, such as the ones that turn 10 into an Int128? or a Half?: the stripped
            // operand would be of a type no conversion reaches. Boxing the result unwraps the nullable.
            Expression stripped = expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked }
                ? expression
                : CounterfactualMembers.Strip(expression);
            value = null;

            if (stripped is ConstantExpression constant)
            {
                value = constant.Value;
                return true;
            }

            if (stripped is LambdaExpression || stripped.Type == typeof(void) || ParameterFinder.Contains(stripped))
                return false;

            try
            {
                value = StackGuard.Interpret(Expression.Lambda<Func<object?>>(Expression.Convert(stripped, typeof(object))))();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    private sealed class ParameterFinder : ExpressionVisitor
    {
        private bool _found;

        internal static bool Contains(Expression expression)
        {
            ParameterFinder finder = new();
            finder.Visit(expression);
            return finder._found;
        }

        // An operand thousands of levels deep (r.Id == 0 + 0 + ... + 0) continues on the large stack.
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node) =>
            StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

        protected override Expression VisitParameter(ParameterExpression node)
        {
            _found = true;
            return node;
        }
    }

    private sealed class PathSubstitution(
        ParameterExpression root,
        Dictionary<string, int> index,
        ParameterExpression values,
        ParameterExpression overrides) : ExpressionVisitor
    {
        // A long chain is walked on StackGuard's large-stack thread once the caller's stack runs low.
        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node) =>
            StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

        protected override Expression VisitMember(MemberExpression node)
        {
            if (CounterfactualMembers.TryGetPath(node, root, out string? key, out _) && index.TryGetValue(key, out int i))
            {
                ConstantExpression position = Expression.Constant(i);
                return Expression.Condition(
                    Expression.ArrayIndex(overrides, position),
                    Expression.Convert(Expression.ArrayIndex(values, position), node.Type),
                    base.VisitMember(node));
            }

            return base.VisitMember(node);
        }
    }
}
