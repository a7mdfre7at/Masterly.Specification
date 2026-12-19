namespace Masterly.Specification;

/// <summary>
/// Applies the filter of a query specification.
/// </summary>
public sealed class WhereStep : IQueryEvaluationStep
{
    private WhereStep()
    {
    }

    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static WhereStep Instance { get; } = new();

    /// <inheritdoc />
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Criteria;

    /// <inheritdoc />
    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) =>
        specification.State.Criteria is { } criteria
            ? source.Where(SpanCallNormalizer.Normalize(criteria.ToExpression()))
            : source;
}
