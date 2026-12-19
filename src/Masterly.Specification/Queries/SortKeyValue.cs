namespace Masterly.Specification;

/// <summary>
/// A part of a sort key as SQL evaluates it, built by <see cref="SortKeyReader"/>: null when one of its
/// <see cref="Links"/> is null, and <see cref="Result"/>, of the type the key writes, otherwise.
/// </summary>
internal sealed record SortKeyValue(Expression Source, IReadOnlyList<SortKeyLink> Links, Expression Result)
{
    /// <summary>
    /// Gets a value indicating whether SQL can find the value null: a link it reads, or the value itself, is declared
    /// nullable and not proven present by the tests on its way.
    /// </summary>
    public bool CanBeNull { get; init; }

    /// <summary>
    /// Gets what is present when a bool value is true.
    /// </summary>
    public IReadOnlyList<Expression> WhenTrue { get; init; } = [];

    /// <summary>
    /// Gets what is present when a bool value is false (not unknown).
    /// </summary>
    public IReadOnlyList<Expression> WhenFalse { get; init; } = [];

    /// <summary>
    /// Gets what is present when an aggregate is taken over rows, for one that has a value over no rows too.
    /// </summary>
    public IReadOnlyList<Expression> WhenRows { get; init; } = [];

    /// <summary>
    /// Gets the value as the test of a conditional, when it differs: EF Core sends a test that negates an ordering
    /// comparison as <c>NOT (a &gt; b)</c>, which is unknown when a value is null.
    /// </summary>
    public SortKeyValue? Test { get; init; }

    /// <summary>
    /// Gets the negation of the value as the test of a conditional, when it differs.
    /// </summary>
    public SortKeyValue? NegatedTest { get; init; }

    /// <summary>
    /// Gets a value indicating whether the elements of a sequence can be null.
    /// </summary>
    public bool ElementsCanBeNull { get; init; }

    /// <summary>
    /// Gets what is present when the value is not null.
    /// </summary>
    public IReadOnlyList<Expression> Present => [.. Links.Select(link => link.Source), Source];

    /// <summary>
    /// Gets the value as a type that holds null, null when a link is.
    /// </summary>
    public Expression OrNull()
    {
        Type type = SortKeyReader.Lift(Result.Type);
        return OrElse(type == Result.Type ? Result : Expression.Convert(Result, type), Expression.Constant(null, type));
    }

    /// <summary>
    /// Gets the value, or <paramref name="fallback"/> when a link is null.
    /// </summary>
    public Expression OrElse(Expression fallback) => OrElse(Result, fallback);

    private Expression OrElse(Expression result, Expression fallback)
    {
        if (Links.Count == 0)
            return result;

        return Expression.Block(
            Links.Select(link => link.Variable).Distinct(),
            Expression.Condition(Links.Select(link => link.IsPresent()).Aggregate(Expression.AndAlso), result, fallback));
    }
}
