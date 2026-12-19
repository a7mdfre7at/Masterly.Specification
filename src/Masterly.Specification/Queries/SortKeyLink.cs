namespace Masterly.Specification;

/// <summary>
/// A value that a sort key reads something of, held in a variable so that it is read once: the key is null in SQL
/// when it is null.
/// </summary>
internal sealed class SortKeyLink(Expression source, Expression value, bool canBeNull)
{
    /// <summary>
    /// Gets the expression as the key writes it.
    /// </summary>
    public Expression Source { get; } = source;

    /// <summary>
    /// Gets the variable that holds the value, which is not null where it is used.
    /// </summary>
    public ParameterExpression Variable { get; } = Expression.Variable(value.Type);

    /// <summary>
    /// Gets a value indicating whether SQL can find the value null, given the declared nullability of what it reads
    /// and the tests on its way.
    /// </summary>
    public bool CanBeNull { get; } = canBeNull;

    /// <summary>
    /// Reads the value into the variable and tests it.
    /// </summary>
    public Expression IsPresent()
    {
        Expression assigned = Expression.Assign(Variable, value);
        return Variable.Type.IsValueType
            ? Expression.Property(assigned, nameof(Nullable<>.HasValue))
            : Expression.ReferenceNotEqual(assigned, Expression.Constant(null, Variable.Type));
    }
}
