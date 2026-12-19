namespace Masterly.Specification;

/// <summary>
/// Applies the ordering of a query specification.
/// </summary>
public sealed class OrderStep : IQueryEvaluationStep
{
    private OrderStep()
    {
    }

    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static OrderStep Instance { get; } = new();

    /// <inheritdoc />
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Shaping;

    /// <inheritdoc />
    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification)
    {
        IReadOnlyList<SortOperation<T>> sorts = specification.State.Sorts;

        for (int i = 0; i < sorts.Count; i++)
            source = sorts[i].Apply(source, isFirst: i == 0);

        return source;
    }
}
