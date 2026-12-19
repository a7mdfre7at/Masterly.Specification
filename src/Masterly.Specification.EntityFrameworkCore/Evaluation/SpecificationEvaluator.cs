namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// The evaluator that applies query specifications to Entity Framework Core queries.
/// </summary>
public static class SpecificationEvaluator
{
    /// <summary>
    /// Gets the evaluator with every Entity Framework step: filter, global query filters,
    /// <c>LIKE</c> search, includes, ordering, loading options and paging.
    /// </summary>
    /// <remarks>
    /// To teach it something new, call <see cref="QueryEvaluator.With"/> with your own
    /// <see cref="IQueryEvaluationStep"/> and pass the result wherever an evaluator is accepted.
    /// </remarks>
    public static QueryEvaluator Default { get; } = new(
        WhereStep.Instance,
        QueryFilterStep.Instance,
        LikeSearchStep.Instance,
        IncludeStep.Instance,
        OrderStep.Instance,
        QueryOptionsStep.Instance,
        PagingStep.Instance);
}
