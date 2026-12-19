namespace Masterly.Specification;

/// <summary>
/// Collects the scorecard thresholds that an expression built during a threshold build, probe or evaluation holds as
/// calls (see <c>ThresholdSpecification&lt;T&gt;.Asked</c>), whatever their entity type, and replaces a call that carries the
/// threshold's expression for the enclosing build with that expression.
/// </summary>
/// <remarks>
/// A deep walk continues on another thread, where the thread's scorecard state is not visible, so whether a threshold
/// leaves the criterion out is decided afterwards, by <see cref="Closes"/>, on the caller's thread.
/// </remarks>
internal sealed class ThresholdCallVisitor : ExpressionVisitor
{
    /// <summary>The name of the method a threshold call invokes, on <see cref="ThresholdSpecification{T}"/>.</summary>
    internal const string MethodName = "Asked";

    private readonly List<object> _thresholds = [];
    private int _depth;

    /// <summary>Whether a threshold the expression holds, in the order they were met, <paramref name="closes"/>.</summary>
    internal bool Closes(Func<object, bool> closes)
    {
        return _thresholds.Any(closes);
    }

    // Continues a deep walk on StackGuard's large stack once the stack runs low below its first levels.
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

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node.Method.Name != MethodName || node.Method.DeclaringType is not { IsGenericType: true } type
            || type.GetGenericTypeDefinition() != typeof(ThresholdSpecification<>))
            return base.VisitMethodCall(node);

        _thresholds.Add(((ConstantExpression)node.Arguments[0]).Value!);
        return node.Arguments[2] is LambdaExpression expression ? Visit(expression.Body) : base.VisitMethodCall(node);
    }
}
