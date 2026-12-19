namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Bypasses the model's global query filters when a query specification asks for it.
/// </summary>
/// <remarks>
/// It belongs to the criteria phase because removing a filter changes which entities match, so a
/// count has to see it too.
/// </remarks>
public sealed class QueryFilterStep : IQueryEvaluationStep
{
    private QueryFilterStep()
    {
    }

    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static QueryFilterStep Instance { get; } = new();

    /// <inheritdoc />
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Criteria;

    /// <inheritdoc />
    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) =>
        specification.IgnoresQueryFilters ? EntityQueryOperations<T>.IgnoreQueryFilters(source) : source;
}
