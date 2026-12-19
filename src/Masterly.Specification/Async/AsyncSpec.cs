namespace Masterly.Specification;

/// <summary>
/// Factory methods for asynchronous specifications.
/// </summary>
public static class AsyncSpec
{
    /// <summary>
    /// Creates an asynchronous specification from a delegate.
    /// </summary>
    public static IAsyncSpecification<T> Create<T>(Func<T, CancellationToken, ValueTask<bool>> predicate)
    {
        return new DelegateAsyncSpecification<T>(predicate ?? throw new ArgumentNullException(nameof(predicate)));
    }

    /// <summary>
    /// Creates an asynchronous specification from a delegate.
    /// </summary>
    public static IAsyncSpecification<T> Create<T>(Func<T, Task<bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);

        return new DelegateAsyncSpecification<T>((obj, _) => new ValueTask<bool>(predicate(obj)));
    }

    /// <summary>
    /// Creates a specification satisfied when every given specification is. They are evaluated in order
    /// and evaluation stops at the first that is not satisfied.
    /// </summary>
    public static IAsyncSpecification<T> All<T>(params IAsyncSpecification<T>[] specifications)
    {
        return new JunctionAsyncSpecification<T>(Validate(specifications), true);
    }

    /// <summary>
    /// Creates a specification satisfied when at least one given specification is. They are evaluated in
    /// order and evaluation stops at the first that is satisfied.
    /// </summary>
    public static IAsyncSpecification<T> AnyOf<T>(params IAsyncSpecification<T>[] specifications)
    {
        return new JunctionAsyncSpecification<T>(Validate(specifications), false);
    }

    private static IAsyncSpecification<T>[] Validate<T>(IAsyncSpecification<T>[] specifications)
    {
        ArgumentNullException.ThrowIfNull(specifications);
        if (specifications.Length == 0)
            throw new ArgumentException("At least one specification is required.", nameof(specifications));
        if (Array.IndexOf(specifications, null) >= 0)
            throw new ArgumentException("Specifications must not be null.", nameof(specifications));

        // A copy, so that later changes to the caller's array do not change the specification.
        return [.. specifications];
    }
}
