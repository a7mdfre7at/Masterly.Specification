namespace Masterly.Specification;

/// <summary>
/// One <c>LIKE</c> search of a <see cref="QuerySpecification{T}"/>: a text member and the pattern it must match.
/// </summary>
/// <typeparam name="T">The type of the items being queried.</typeparam>
public sealed class SearchCriterion<T>
{
    private Func<T, string?>? _compiled;

    internal SearchCriterion(Expression<Func<T, string?>> selector, string pattern, int group)
    {
        Selector = selector;
        Pattern = pattern;
        Group = group;
    }

    /// <summary>
    /// Gets the expression that selects the text to search.
    /// </summary>
    public Expression<Func<T, string?>> Selector { get; }

    /// <summary>
    /// Gets the <c>LIKE</c> pattern. See <see cref="LikePattern"/> for the wildcards.
    /// </summary>
    public string Pattern { get; }

    /// <summary>
    /// Gets the group. Searches in the same group are alternatives; every group must match.
    /// </summary>
    public int Group { get; }

    /// <summary>
    /// Returns whether the selected text of <paramref name="item"/> matches the pattern.
    /// </summary>
    public bool IsMatch(T item) => LikePattern.IsMatch((_compiled ??= Selector.Compile())(item), Pattern);

    /// <inheritdoc />
    public override string ToString() => $"{ExpressionFormatter.Format(Selector)} LIKE '{Pattern}'";
}
