namespace Masterly.Specification;

/// <summary>
/// Replaces every occurrence of one parameter with an arbitrary expression.
/// </summary>
internal sealed class ExpressionParameterReplacer : ExpressionVisitor
{
    private readonly ParameterExpression _parameter;
    private readonly Expression _replacement;
    private int _depth;

    private ExpressionParameterReplacer(ParameterExpression parameter, Expression replacement)
    {
        _parameter = parameter;
        _replacement = replacement;
    }

    internal static Expression Replace(Expression body, ParameterExpression parameter, Expression replacement)
    {
        return new ExpressionParameterReplacer(parameter, replacement).Visit(body);
    }

    // Continues a deep walk on StackGuard's large stack once the stack runs low, as ParameterRebinder does.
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

    // A nested lambda that redeclares the parameter shadows it: the reads inside are its own.
    protected override Expression VisitLambda<T>(Expression<T> node)
    {
        return node.Parameters.Contains(_parameter) ? node : base.VisitLambda(node);
    }

    protected override Expression VisitParameter(ParameterExpression node)
    {
        return node == _parameter ? _replacement : base.VisitParameter(node);
    }
}
