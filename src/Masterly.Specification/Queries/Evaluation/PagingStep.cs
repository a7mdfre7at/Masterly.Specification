namespace Masterly.Specification;

/// <summary>
/// Applies the keyset position, skip and take of a query specification.
/// </summary>
public sealed class PagingStep : IQueryEvaluationStep
{
    private PagingStep()
    {
    }

    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static PagingStep Instance { get; } = new();

    /// <inheritdoc />
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Paging;

    /// <inheritdoc />
    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) =>
        Page(Seek(source, specification), specification.SkipCount, specification.TakeCount);

    internal static IQueryable<T> Seek<T>(IQueryable<T> source, QuerySpecification<T> specification) =>
        specification.State.Seek is { } seek ? source.Where(seek) : source;

    internal static IQueryable<TItem> Page<TItem>(IQueryable<TItem> source, int? skip, int? take)
    {
        if (skip is { } skipCount)
            source = source.Skip(skipCount);

        if (take is { } takeCount)
            source = source.Take(takeCount);

        return source;
    }
}
