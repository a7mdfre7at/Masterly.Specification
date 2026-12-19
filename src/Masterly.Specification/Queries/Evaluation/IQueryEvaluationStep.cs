namespace Masterly.Specification;

/// <summary>
/// Applies one aspect of a <see cref="QuerySpecification{T}"/> to a query. A
/// <see cref="QueryEvaluator"/> is a list of these.
/// </summary>
/// <remarks>
/// Implement it to teach an evaluator something new, typically by reading a value that a custom
/// builder method stored in <see cref="QuerySpecification{T}.Items"/>.
/// </remarks>
public interface IQueryEvaluationStep
{
    /// <summary>
    /// Gets the stage this step belongs to, which decides when it runs.
    /// </summary>
    QueryEvaluationPhase Phase { get; }

    /// <summary>
    /// Returns <paramref name="source"/> with this step's part of the specification applied, or
    /// unchanged when the specification does not ask for it.
    /// </summary>
    IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification);
}
