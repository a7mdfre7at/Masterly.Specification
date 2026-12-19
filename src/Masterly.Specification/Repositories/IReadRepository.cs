namespace Masterly.Specification;

/// <summary>
/// Reads entities through query specifications. The data store behind it is whatever the
/// implementation chooses; <see cref="InMemoryRepository{T}"/> keeps them in a list, and the
/// Entity Framework Core package provides one over a <c>DbContext</c>.
/// </summary>
/// <remarks>
/// It is the sum of <see cref="IEntityFinder{T}"/>, <see cref="IEntityLister{T}"/> and <see cref="IEntityCounter{T}"/>,
/// so code that needs only one of them can ask for that one.
/// </remarks>
/// <typeparam name="T">The type of the entities.</typeparam>
public interface IReadRepository<T> : IEntityFinder<T>, IEntityLister<T>, IEntityCounter<T>
    where T : class;
