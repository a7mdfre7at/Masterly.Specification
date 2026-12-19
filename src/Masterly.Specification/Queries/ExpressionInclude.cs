namespace Masterly.Specification;

/// <summary>
/// An include given as navigation expressions: the first selects a navigation of the queried type,
/// and each one after it continues from the navigation before it.
/// </summary>
public sealed class ExpressionInclude : IncludeDescriptor
{
    private readonly List<LambdaExpression> _steps;

    internal ExpressionInclude(LambdaExpression navigation)
    {
        _steps = [navigation];
    }

    private ExpressionInclude(IEnumerable<LambdaExpression> steps)
    {
        _steps = [.. steps];
    }

    /// <summary>
    /// Gets the navigation expressions in order: the include first, then each "then include".
    /// </summary>
    public IReadOnlyList<LambdaExpression> Steps => _steps;

    /// <inheritdoc />
    public override string Path => string.Join('.', _steps.Select(static step => MemberPath(step.Body)));

    internal void Append(LambdaExpression navigation) => _steps.Add(navigation);

    internal ExpressionInclude Copy() => new(_steps);

    // A filtered include such as c => c.Orders.Where(o => o.IsOpen) is a call whose first argument
    // is the navigation, so the path is read through it.
    private static string MemberPath(Expression expression) => expression switch
    {
        MemberExpression { Expression: MemberExpression parent } member => $"{MemberPath(parent)}.{member.Member.Name}",
        MemberExpression member => member.Member.Name,
        UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs } conversion => MemberPath(conversion.Operand),
        MethodCallExpression { Object: null, Arguments: [Expression first, ..] } => MemberPath(first),
        MethodCallExpression { Object: { } instance } => MemberPath(instance),
        _ => expression.ToString()
    };
}
