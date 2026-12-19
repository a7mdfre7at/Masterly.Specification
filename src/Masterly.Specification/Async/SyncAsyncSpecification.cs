namespace Masterly.Specification;

internal sealed class SyncAsyncSpecification<T> : IAsyncSpecification<T>
{
    private readonly ISpecification<T> _specification;

    internal SyncAsyncSpecification(ISpecification<T> specification)
    {
        _specification = specification;
    }

    public ValueTask<bool> IsSatisfiedByAsync(T obj, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new ValueTask<bool>(_specification.IsSatisfiedBy(obj));
    }
}
