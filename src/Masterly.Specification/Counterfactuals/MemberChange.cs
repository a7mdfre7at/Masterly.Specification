namespace Masterly.Specification;

/// <summary>
/// One member's change within a <see cref="Counterfactual"/>.
/// </summary>
public sealed class MemberChange
{
    internal MemberChange(string member, object? from, object? to, bool isExample)
    {
        Member = member;
        From = from;
        To = to;
        IsExample = isExample;
    }

    /// <summary>
    /// Gets the member path, such as <c>Address.City</c>.
    /// </summary>
    public string Member { get; }

    /// <summary>
    /// Gets the member's current value.
    /// </summary>
    public object? From { get; }

    /// <summary>
    /// Gets the proposed value: the closest value that achieves the outcome, as far as the search can tell.
    /// </summary>
    public object? To { get; }

    /// <summary>
    /// Gets a value indicating whether <see cref="To"/> is merely one of many values that would do,
    /// such as an empty string standing for "any value other than null".
    /// </summary>
    public bool IsExample { get; }

    public override string ToString()
    {
        string text = Member + ": " + ExpressionFormatter.FormatValue(From) + " -> " + ExpressionFormatter.FormatValue(To);
        return IsExample ? text + " (for example)" : text;
    }
}
