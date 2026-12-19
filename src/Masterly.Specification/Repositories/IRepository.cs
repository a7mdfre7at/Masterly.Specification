namespace Masterly.Specification;

/// <summary>
/// Reads and changes entities. Each change is saved before the method returns.
/// </summary>
/// <remarks>It is the sum of <see cref="IReadRepository{T}"/> and <see cref="IWriteRepository{T}"/>.</remarks>
/// <typeparam name="T">The type of the entities.</typeparam>
public interface IRepository<T> : IReadRepository<T>, IWriteRepository<T>
    where T : class;
