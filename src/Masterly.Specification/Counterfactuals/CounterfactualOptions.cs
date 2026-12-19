namespace Masterly.Specification;

/// <summary>
/// Limits the changes a counterfactual search may propose, so that every suggestion is one the person
/// or process receiving it could actually carry out.
/// </summary>
public sealed class CounterfactualOptions<T>
{
    internal HashSet<string> Frozen { get; } = [];

    internal Dictionary<string, int> Directions { get; } = [];

    internal Dictionary<string, List<object?>> Considered { get; } = [];

    /// <summary>
    /// Gets or sets the largest number of members a single suggestion may change, from 1 to 6.
    /// The default is 3, or 1 for <c>NearMisses</c>.
    /// </summary>
    public int MaxChanges
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 6);
            field = value;
        }
    } = 3;

    /// <summary>
    /// Never proposes a change to the member: a date of birth, a country of residence.
    /// </summary>
    public CounterfactualOptions<T> Freeze<TMember>(Expression<Func<T, TMember>> member)
    {
        Frozen.Add(CounterfactualMembers.KeyOf(member, nameof(member)));
        return this;
    }

    /// <summary>
    /// Only proposes values greater than the current one: an age, a number of years of service.
    /// </summary>
    public CounterfactualOptions<T> OnlyIncrease<TMember>(Expression<Func<T, TMember>> member)
    {
        Directions[CounterfactualMembers.KeyOf(member, nameof(member))] = 1;
        return this;
    }

    /// <summary>
    /// Only proposes values smaller than the current one: a debt that can be paid down.
    /// </summary>
    public CounterfactualOptions<T> OnlyDecrease<TMember>(Expression<Func<T, TMember>> member)
    {
        Directions[CounterfactualMembers.KeyOf(member, nameof(member))] = -1;
        return this;
    }

    /// <summary>
    /// Adds values the search tries for the member, beyond the ones it reads from the specification.
    /// </summary>
    public CounterfactualOptions<T> Consider<TMember>(Expression<Func<T, TMember>> member, params IEnumerable<TMember> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        string key = CounterfactualMembers.KeyOf(member, nameof(member));
        if (!Considered.TryGetValue(key, out List<object?>? list))
            Considered[key] = list = [];

        foreach (TMember value in values)
            list.Add(value);

        return this;
    }
}
