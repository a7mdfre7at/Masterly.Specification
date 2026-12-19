namespace Masterly.Specification;

internal sealed class NotAsyncSpecification<T> : IAsyncSpecification<T>
{
    private readonly IAsyncSpecification<T> _specification;

    internal NotAsyncSpecification(IAsyncSpecification<T> specification)
    {
        _specification = specification;
    }

    public async ValueTask<bool> IsSatisfiedByAsync(T obj, CancellationToken cancellationToken = default)
    {
        return !await _specification.IsSatisfiedByAsync(obj, cancellationToken).ConfigureAwait(false);
    }
}
