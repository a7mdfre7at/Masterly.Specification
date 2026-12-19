namespace Masterly.Specification;

internal sealed class DelegateAsyncSpecification<T> : IAsyncSpecification<T>
{
    private readonly Func<T, CancellationToken, ValueTask<bool>> _predicate;

    internal DelegateAsyncSpecification(Func<T, CancellationToken, ValueTask<bool>> predicate)
    {
        _predicate = predicate;
    }

    public ValueTask<bool> IsSatisfiedByAsync(T obj, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _predicate(obj, cancellationToken);
    }
}
