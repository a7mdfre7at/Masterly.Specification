namespace Masterly.Specification;

/// <summary>
/// Implemented by specifications that decorate another specification without changing its meaning,
/// so that analysis can see through them.
/// </summary>
internal interface ISpecificationWrapper<T>
{
    ISpecification<T> Inner { get; }
}
