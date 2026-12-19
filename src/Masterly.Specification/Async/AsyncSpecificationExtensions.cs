using System.Runtime.CompilerServices;

namespace Masterly.Specification;

/// <summary>
/// Extension methods for composing and applying asynchronous specifications.
/// </summary>
public static class AsyncSpecificationExtensions
{
    /// <summary>
    /// Adapts a synchronous specification so it can be combined with asynchronous ones.
    /// </summary>
    public static IAsyncSpecification<T> ToAsync<T>(this ISpecification<T> specification)
    {
        return new SyncAsyncSpecification<T>(specification ?? throw new ArgumentNullException(nameof(specification)));
    }

    /// <summary>
    /// Requires both specifications. The second is only evaluated when the first is satisfied, so put the
    /// cheap check first.
    /// </summary>
    public static IAsyncSpecification<T> And<T>(this IAsyncSpecification<T> first, IAsyncSpecification<T> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return AsyncSpec.All(first, second);
    }

    /// <summary>
    /// Requires both specifications. The second is only evaluated when the first is satisfied.
    /// </summary>
    public static IAsyncSpecification<T> And<T>(this IAsyncSpecification<T> first, ISpecification<T> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return AsyncSpec.All(first, second.ToAsync());
    }

    /// <summary>
    /// Requires either specification. The second is only evaluated when the first is not satisfied.
    /// </summary>
    public static IAsyncSpecification<T> Or<T>(this IAsyncSpecification<T> first, IAsyncSpecification<T> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return AsyncSpec.AnyOf(first, second);
    }

    /// <summary>
    /// Requires either specification. The second is only evaluated when the first is not satisfied.
    /// </summary>
    public static IAsyncSpecification<T> Or<T>(this IAsyncSpecification<T> first, ISpecification<T> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        return AsyncSpec.AnyOf(first, second.ToAsync());
    }

    /// <summary>
    /// Negates an asynchronous specification.
    /// </summary>
    public static IAsyncSpecification<T> Not<T>(this IAsyncSpecification<T> specification)
    {
        return new NotAsyncSpecification<T>(specification ?? throw new ArgumentNullException(nameof(specification)));
    }

    /// <summary>
    /// Filters an asynchronous stream to the elements that satisfy the specification.
    /// </summary>
    public static async IAsyncEnumerable<T> WhereAsync<T>(
        this IAsyncEnumerable<T> source,
        IAsyncSpecification<T> specification,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        await foreach (T item in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (await specification.IsSatisfiedByAsync(item, cancellationToken).ConfigureAwait(false))
                yield return item;
        }
    }

    /// <summary>
    /// Filters a sequence to the elements that satisfy the specification, one element at a time.
    /// </summary>
    public static async IAsyncEnumerable<T> WhereAsync<T>(
        this IEnumerable<T> source,
        IAsyncSpecification<T> specification,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        foreach (T item in source)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await specification.IsSatisfiedByAsync(item, cancellationToken).ConfigureAwait(false))
                yield return item;
        }
    }

    /// <summary>
    /// Determines whether every element satisfies the specification, stopping at the first that does not.
    /// </summary>
    public static async ValueTask<bool> IsSatisfiedByAllAsync<T>(
        this IAsyncSpecification<T> specification,
        IEnumerable<T> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        ArgumentNullException.ThrowIfNull(items);

        foreach (T item in items)
        {
            if (!await specification.IsSatisfiedByAsync(item, cancellationToken).ConfigureAwait(false))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Determines whether any element satisfies the specification, stopping at the first that does.
    /// </summary>
    public static async ValueTask<bool> IsSatisfiedByAnyAsync<T>(
        this IAsyncSpecification<T> specification,
        IEnumerable<T> items,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(specification);

        ArgumentNullException.ThrowIfNull(items);

        foreach (T item in items)
        {
            if (await specification.IsSatisfiedByAsync(item, cancellationToken).ConfigureAwait(false))
                return true;
        }

        return false;
    }
}
