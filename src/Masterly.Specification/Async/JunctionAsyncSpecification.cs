namespace Masterly.Specification;

internal sealed class JunctionAsyncSpecification<T> : IAsyncSpecification<T>
{
    private readonly IAsyncSpecification<T>[] _specifications;
    private readonly bool _requireAll;

    internal JunctionAsyncSpecification(IAsyncSpecification<T>[] specifications, bool requireAll)
    {
        _specifications = specifications;
        _requireAll = requireAll;
    }

    public async ValueTask<bool> IsSatisfiedByAsync(T obj, CancellationToken cancellationToken = default)
    {
        foreach (IAsyncSpecification<T> specification in _specifications)
        {
            bool satisfied = await specification.IsSatisfiedByAsync(obj, cancellationToken).ConfigureAwait(false);

            // AND stops at the first failure, OR at the first success.
            if (satisfied != _requireAll)
                return satisfied;
        }

        return _requireAll;
    }
}
