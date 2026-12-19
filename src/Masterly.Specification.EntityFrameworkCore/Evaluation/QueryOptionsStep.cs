namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Applies the options of a query specification that change how Entity Framework loads the results
/// without changing which results there are: tracking, split queries, auto-includes and tags.
/// </summary>
public sealed class QueryOptionsStep : IQueryEvaluationStep
{
    private QueryOptionsStep()
    {
    }

    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static QueryOptionsStep Instance { get; } = new();

    /// <inheritdoc />
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Shaping;

    /// <inheritdoc />
    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification)
    {
        source = specification.Tracking switch
        {
            QueryTracking.NoTracking => EntityQueryOperations<T>.AsNoTracking(source),
            QueryTracking.NoTrackingWithIdentityResolution => EntityQueryOperations<T>.AsNoTrackingWithIdentityResolution(source),
            QueryTracking.Tracking => EntityQueryOperations<T>.AsTracking(source),
            _ => source
        };

        if (specification.IsSplitQuery)
            source = EntityQueryOperations<T>.AsSplitQuery(source);

        if (specification.IgnoresAutoIncludes)
            source = EntityQueryOperations<T>.IgnoreAutoIncludes(source);

        foreach (string tag in specification.Tags)
            source = source.TagWith(tag);

        return source;
    }
}
