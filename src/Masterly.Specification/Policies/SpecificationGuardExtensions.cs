namespace Masterly.Specification;

/// <summary>
/// Extension methods that enforce specifications as guard clauses.
/// </summary>
public static class SpecificationGuardExtensions
{
    /// <summary>
    /// Throws when <paramref name="obj"/> does not satisfy the specification. The exception lists the
    /// conditions that failed and the values they saw.
    /// </summary>
    /// <exception cref="SpecificationNotSatisfiedException">The object does not satisfy the specification.</exception>
    public static void EnsureSatisfiedBy<T>(this ISpecification<T> specification, T obj, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (specification.IsSatisfiedBy(obj))
            return;

        IReadOnlyList<string> reasons = specification.Trace(obj).GetFailureReasons();
        string summary = message ?? "The specification was not satisfied";

        throw new SpecificationNotSatisfiedException(
            reasons.Count == 0 ? summary + "." : summary + ": " + string.Join("; ", reasons) + ".", reasons);
    }
}
