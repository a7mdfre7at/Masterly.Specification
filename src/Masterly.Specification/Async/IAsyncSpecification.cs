namespace Masterly.Specification;

/// <summary>
/// A specification whose check needs asynchronous work, such as a database lookup or a call to another
/// service. Asynchronous specifications are evaluated in memory only; they have no expression form.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public interface IAsyncSpecification<in T>
{
    /// <summary>
    /// Determines whether the specification is satisfied by the given object.
    /// </summary>
    ValueTask<bool> IsSatisfiedByAsync(T obj, CancellationToken cancellationToken = default);
}
