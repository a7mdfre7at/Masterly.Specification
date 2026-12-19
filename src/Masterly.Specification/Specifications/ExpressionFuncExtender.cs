namespace Masterly.Specification;

/// <summary>
/// Represents the extender for Expression[Func[T, bool]] type.
/// This is part of the solution which solves
/// the expression parameter problem when going to Entity Framework.
/// For more information about this solution please refer to http://blogs.msdn.com/b/meek/archive/2008/05/02/linq-to-entities-combining-predicates.aspx.
/// </summary>
public static class ExpressionFuncExtender
{
    // Parameters created below for a merged lambda. Only lambdas built from a merged lambda declare them.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ParameterExpression, object> OwnedParameters = new();

    // With rebindFirst, the roles below are swapped: the first lambda is rebound onto the second one's parameters, so
    // that composing a small operand with a large one walks only the small one (a chain nested on the right). The
    // merged body still holds the first body first.
    internal static Expression<T> Compose<T>(this Expression<T> first, Expression<T> second,
        Func<Expression, Expression, Expression> merge, bool rebindFirst = false)
    {
        if (rebindFirst)
        {
            Expression<T> kept = second;
            if (kept.Parameters.All(static p => OwnedParameters.TryGetValue(p, out _))
                ? !DeclaresAny(first.Body, kept.Parameters, readValues: true)
                : !PassesProviderValues(first.Body) && !DeclaresAny(first.Body, kept.Parameters, readValues: false))
            {
                Dictionary<ParameterExpression, ParameterExpression> map = kept.Parameters.Select((k, i) => new { k, f = first.Parameters[i] })
                    .ToDictionary(static p => p.f, static p => p.k);

                return Expression.Lambda<T>(merge(ParameterRebinder.ReplaceParameters(map, first.Body), kept.Body), kept.Parameters);
            }
        }

        // Usually the second lambda is rebound onto the first one's parameters, which keeps a long chain folded
        // one operand at a time linear: the first body, which is the chain so far, is reused as it is. A caller's own
        // parameter is not reused when the second body passes a lambda or a query to a method as a value (a method
        // call, a property, an array element, a captured query): the provider inlines it, and it may declare that
        // parameter without it being readable here. A merged lambda's own parameters can only be declared by a merged
        // lambda the caller holds and passes back, so they are reused when every such value can be read and none of
        // them declares them, which keeps a fold of operands that pass captured queries or lambdas linear too.
        else if (first.Parameters.All(static p => OwnedParameters.TryGetValue(p, out _))
            ? !DeclaresAny(second.Body, first.Parameters, readValues: true)
            : !PassesProviderValues(second.Body) && !DeclaresAny(second.Body, first.Parameters, readValues: false))
        {
            Dictionary<ParameterExpression, ParameterExpression> map = first.Parameters.Select((f, i) => new { f, s = second.Parameters[i] })
                .ToDictionary(static p => p.s, static p => p.f);

            return Expression.Lambda<T>(merge(first.Body, ParameterRebinder.ReplaceParameters(map, second.Body)), first.Parameters);
        }

        // Otherwise the merged lambda gets fresh parameters, so no lambda embedded in the second body (Property.Any(spec),
        // or a lambda read through a closure), or inlined from it later by a query provider, can redeclare them. The
        // equality comparer matches lambda parameters by position, so compiled delegates are still reused.
        ParameterExpression[] parameters = first.Parameters.Select(static p => Expression.Parameter(p.Type, p.Name)).ToArray();
        foreach (ParameterExpression parameter in parameters)
            OwnedParameters.Add(parameter, parameters);

        Expression firstBody = ParameterRebinder.ReplaceParameters(
            first.Parameters.Select((p, i) => (p, parameters[i])).ToDictionary(), first.Body);
        Expression secondBody = ParameterRebinder.ReplaceParameters(
            second.Parameters.Select((p, i) => (p, parameters[i])).ToDictionary(), second.Body);

        return Expression.Lambda<T>(merge(firstBody, secondBody), parameters);
    }

    // How deep a walk goes before it checks the stack. A fold composes one shallow operand at a time, and a walk that
    // started a thread whenever it found the stack low would start several per operand on a stack already low.
    internal const int UnguardedDepth = 32;

    // Continues a deep walk on StackGuard's large stack once the stack runs low.
    private abstract class GuardedVisitor : ExpressionVisitor
    {
        private int _depth;

        public override Expression? Visit(Expression? node)
        {
            if (_depth >= UnguardedDepth && !StackGuard.HasSufficientStack())
                return StackGuard.RunOnEmptyStack(Visit, node);

            _depth++;
            try
            {
                return base.Visit(node);
            }
            finally
            {
                _depth--;
            }
        }
    }

    private static bool PassesProviderValues(Expression body)
    {
        ProviderValueFinder finder = new();
        finder.Visit(body);
        return finder.Found;
    }

    // Finds a method argument that a provider evaluates and inlines: a lambda that is not written in place (written in
    // place it is a Quote), a query that is not built by Queryable from its own arguments, or a captured value that is
    // a query whatever its static type (IEnumerable<T> highOnes = context.Set<T>().Where(...)). A sequence typed as an
    // interface that cannot be read without running user code (a property, a cast, an array element) and does not
    // depend on a parameter may hold a query too, so it counts as one.
    private sealed class ProviderValueFinder : GuardedVisitor
    {
        private readonly Dictionary<Expression, bool> _known = new();

        public bool Found { get; private set; }

        public override Expression? Visit(Expression? node) => Found ? node : base.Visit(node);

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            Found = node.Arguments.Any(a => IsProviderValue(a, _known));

            return base.VisitMethodCall(node);
        }

        // known records, for the nodes already walked for a parameter, whether they hold one.
        internal static bool IsProviderValue(Expression a, Dictionary<Expression, bool> known) =>
            a.NodeType != ExpressionType.Quote && typeof(LambdaExpression).IsAssignableFrom(a.Type)
            || typeof(IQueryable).IsAssignableFrom(a.Type) && !(a is MethodCallExpression call && call.Method.DeclaringType == typeof(Queryable))
            || (LambdaDeclarationFinder.TryRead(a, out object? value) ? value is IQueryable : MayHoldQuery(a, known));

        private static bool MayHoldQuery(Expression argument, Dictionary<Expression, bool> known)
        {
            if (!argument.Type.IsInterface || !typeof(System.Collections.IEnumerable).IsAssignableFrom(argument.Type))
                return false;

            ParameterFinder finder = new(known);
            finder.Visit(argument);
            return !finder.Found;
        }
    }

    // Records, for each node it walks to the end, whether it holds a parameter, so that a sequence argument nested in
    // another one (a nest of Concat calls) is not walked again.
    private sealed class ParameterFinder(Dictionary<Expression, bool> known) : GuardedVisitor
    {
        public bool Found { get; private set; }

        public override Expression? Visit(Expression? node)
        {
            if (Found || node is null)
                return node;

            if (known.TryGetValue(node, out bool found))
            {
                Found = found;
                return node;
            }

            base.Visit(node);
            known[node] = Found;
            return node;
        }

        protected override Expression VisitParameter(ParameterExpression node)
        {
            Found = true;
            return node;
        }
    }

    // With readValues, also walks the tree of every query read as a value, and counts a lambda or query passed to a
    // method as a value that cannot be read here as declaring the parameters.
    internal static bool DeclaresAny(Expression body, IReadOnlyCollection<ParameterExpression> parameters, bool readValues)
    {
        LambdaDeclarationFinder finder = new(parameters, readValues);
        finder.Visit(body);
        return finder.Found;
    }

    private sealed class LambdaDeclarationFinder(IReadOnlyCollection<ParameterExpression> parameters, bool readValues) : GuardedVisitor
    {
        // Lambdas and queries already walked, by reference: a recursive lambda reads itself through its closure, a
        // query's tree can hold the query itself, and a value shared by many closures is walked once.
        private readonly HashSet<object> visited = new(ReferenceEqualityComparer.Instance);

        private readonly Dictionary<Expression, bool> _known = new();

        // The values read so far, by node: each level of a chain of fields reads the chain below it.
        private readonly Dictionary<Expression, (bool Read, object? Value)> _read = new();

        public bool Found { get; private set; }

        public override Expression? Visit(Expression? node) => Found ? node : base.Visit(node);

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            if (!visited.Add(node))
                return node;

            if (node.Parameters.Any(parameters.Contains))
            {
                Found = true;
                return node;
            }

            return base.VisitLambda(node);
        }

        // A lambda can also arrive as a value, inlined later by a query provider: a constant, or a closure field
        // read as in c.Children.AsQueryable().Any(predicate).
        protected override Expression VisitConstant(ConstantExpression node)
        {
            ReadValue(node.Value);

            return node;
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            return WalksValueOf(node) ? node : base.VisitMember(node);
        }

        protected override Expression VisitBinary(BinaryExpression node)
        {
            return node.NodeType == ExpressionType.ArrayIndex && WalksValueOf(node) ? node : base.VisitBinary(node);
        }

        // Every form ReadNode can read has its value walked: a constant in VisitConstant, a field and an array element
        // through here, and a cast through its operand. A form added there needs its walk here too.
        private bool WalksValueOf(Expression node)
        {
            return (readValues || typeof(LambdaExpression).IsAssignableFrom(node.Type))
                && TryRead(node, out object? value, 0, _read) && ReadValue(value);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (readValues && node.Arguments.Any(a => ProviderValueFinder.IsProviderValue(a, _known) && !TryRead(a, out _)))
            {
                Found = true;
                return node;
            }

            return base.VisitMethodCall(node);
        }

        private bool ReadValue(object? value)
        {
            if (value is LambdaExpression lambda)
            {
                Visit(lambda);
                return true;
            }

            if (readValues && value is IQueryable query && visited.Add(query))
            {
                Visit(query.Expression);
                return true;
            }

            return false;
        }

        // Reads a chain of fields rooted at a constant (how closures hold captured variables), also through a cast
        // that calls no method and an array element, without running property getters or other user code.
        internal static bool TryRead(Expression? node, out object? value)
        {
            return TryRead(node, out value, 0, null);
        }

        // With read, a node read before is not read again.
        private static bool TryRead(Expression? node, out object? value, int depth, Dictionary<Expression, (bool Read, object? Value)>? read)
        {
            if (read is null || node is null)
                return ReadNode(node, out value, depth, read);

            if (!read.TryGetValue(node, out (bool Read, object? Value) known))
            {
                known.Read = ReadNode(node, out known.Value, depth, read);
                read[node] = known;
            }

            value = known.Value;
            return known.Read;
        }

        // A long chain is read on StackGuard's large stack once the stack runs low below its first levels.
        private static bool ReadNode(Expression? node, out object? value, int depth, Dictionary<Expression, (bool Read, object? Value)>? read)
        {
            if (depth >= UnguardedDepth && !StackGuard.HasSufficientStack())
            {
                (bool result, object? readValue) = StackGuard.RunOnEmptyStack(static s => (TryRead(s.node, out object? v, 0, s.read), v), (node, read));
                value = readValue;
                return result;
            }

            value = null;
            if (node is ConstantExpression constant)
            {
                value = constant.Value;
                return true;
            }

            if (node is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } cast
                && !(cast.Type.IsValueType && cast.Operand.Type.IsValueType))
                return TryRead(cast.Operand, out value, depth + 1, read);

            if (node is BinaryExpression { NodeType: ExpressionType.ArrayIndex } element)
            {
                if (!TryRead(element.Left, out object? array, depth + 1, read) || array is not Array items
                    || !TryRead(element.Right, out object? index, depth + 1, read) || index is not int position
                    || position < 0 || position >= items.Length)
                    return false;

                value = items.GetValue(position);
                return true;
            }

            if (node is not MemberExpression { Member: System.Reflection.FieldInfo field } member)
                return false;

            object? target = null;
            if (member.Expression is not null && (!TryRead(member.Expression, out target, depth + 1, read) || target is null))
                return false;

            value = field.GetValue(target);
            return true;
        }
    }

    /// <summary>
    /// Combines two given expressions by using the AND semantics.
    /// </summary>
    /// <typeparam name="T">The type of the object.</typeparam>
    /// <param name="first">The first part of the expression.</param>
    /// <param name="second">The second part of the expression.</param>
    /// <returns>The combined expression.</returns>
    public static Expression<Func<T, bool>> And<T>(this Expression<Func<T, bool>> first,
        Expression<Func<T, bool>> second)
    {
        return first.Compose(second, Expression.AndAlso);
    }

    /// <summary>
    /// Combines two given expressions by using the OR semantics.
    /// </summary>
    /// <typeparam name="T">The type of the object.</typeparam>
    /// <param name="first">The first part of the expression.</param>
    /// <param name="second">The second part of the expression.</param>
    /// <returns>The combined expression.</returns>
    public static Expression<Func<T, bool>> Or<T>(this Expression<Func<T, bool>> first,
        Expression<Func<T, bool>> second)
    {
        return first.Compose(second, Expression.OrElse);
    }

    /// <summary>
    /// Negates a predicate, keeping its parameters.
    /// </summary>
    internal static Expression<Func<T, bool>> Negate<T>(this Expression<Func<T, bool>> expression)
    {
        return Expression.Lambda<Func<T, bool>>(Expression.Not(expression.Body), expression.Parameters);
    }
}
