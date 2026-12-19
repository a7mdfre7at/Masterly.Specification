namespace Masterly.Specification;

/// <summary>
/// Represents the parameter rebinder used for rebinding the parameters
/// for the given expressions. This is part of the solution which solves
/// the expression parameter problem when going to Entity Framework.
/// For more information about this solution please refer to http://blogs.msdn.com/b/meek/archive/2008/05/02/linq-to-entities-combining-predicates.aspx.
/// </summary>
internal class ParameterRebinder : ExpressionVisitor
{
    private readonly Dictionary<ParameterExpression, ParameterExpression> _map;

    private int _depth;

    internal ParameterRebinder(Dictionary<ParameterExpression, ParameterExpression> map)
    {
        _map = map;
    }

    internal static Expression ReplaceParameters(Dictionary<ParameterExpression, ParameterExpression> map,
        Expression exp)
    {
        return new ParameterRebinder(map).Visit(exp);
    }

    // Continues a deep walk on StackGuard's large stack once the stack runs low, as ExpressionFuncExtender's finders do.
    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node)
    {
        if (_depth >= ExpressionFuncExtender.UnguardedDepth && !StackGuard.HasSufficientStack())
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

    // A nested lambda that redeclares a mapped parameter shadows it: the lambda keeps its own parameter, so rebinding
    // never makes it redeclare the replacement.
    protected override Expression VisitLambda<T>(Expression<T> node)
    {
        List<(ParameterExpression Parameter, ParameterExpression Replacement)> shadowed = [];
        foreach (ParameterExpression parameter in node.Parameters)
        {
            if (_map.Remove(parameter, out ParameterExpression? replacement))
                shadowed.Add((parameter, replacement));
        }

        try
        {
            return base.VisitLambda(node);
        }
        finally
        {
            foreach ((ParameterExpression parameter, ParameterExpression replacement) in shadowed)
                _map[parameter] = replacement;
        }
    }

    protected override Expression VisitParameter(ParameterExpression node)
    {
        if (_map.TryGetValue(node, out ParameterExpression? replacement))
        {
            node = replacement;
        }

        return base.VisitParameter(node);
    }
}
