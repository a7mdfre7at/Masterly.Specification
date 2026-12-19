namespace Masterly.Specification;

/// <summary>
/// Turns a <see cref="QuerySpecification{T}"/> into a query by running a list of steps over a source.
/// </summary>
/// <remarks>
/// <see cref="Default"/> knows the standard LINQ operators and nothing provider-specific. A provider
/// package supplies an evaluator with more steps; add your own with <see cref="With"/>.
/// </remarks>
public class QueryEvaluator
{
    private readonly IQueryEvaluationStep[] _steps;

    /// <summary>
    /// Creates an evaluator with the standard steps: filter, search, ordering and paging.
    /// </summary>
    public QueryEvaluator()
        : this(WhereStep.Instance, SearchStep.Instance, OrderStep.Instance, PagingStep.Instance)
    {
    }

    /// <summary>
    /// Creates an evaluator from the given steps. They run grouped by <see cref="IQueryEvaluationStep.Phase"/>,
    /// and in the order given within a phase.
    /// </summary>
    public QueryEvaluator(params IEnumerable<IQueryEvaluationStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        // OrderBy is a stable sort, so steps of the same phase keep the order they were given in.
        _steps = [.. steps.OrderBy(static step => step.Phase)];
    }

    /// <summary>
    /// Gets the evaluator with the standard steps only.
    /// </summary>
    public static QueryEvaluator Default { get; } = new();

    /// <summary>
    /// Gets the steps in the order they run.
    /// </summary>
    public IReadOnlyList<IQueryEvaluationStep> Steps => _steps;

    /// <summary>
    /// Returns a new evaluator that also runs the given steps.
    /// </summary>
    public QueryEvaluator With(params IEnumerable<IQueryEvaluationStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        return new QueryEvaluator([.. _steps, .. steps]);
    }

    /// <summary>
    /// Returns a new evaluator in which every step of type <typeparamref name="TStep"/> is replaced.
    /// </summary>
    public QueryEvaluator Replace<TStep>(IQueryEvaluationStep replacement)
        where TStep : IQueryEvaluationStep
    {
        ArgumentNullException.ThrowIfNull(replacement);

        return new QueryEvaluator(_steps.Select(step => step is TStep ? replacement : step));
    }

    /// <summary>
    /// Applies a query specification to a source.
    /// </summary>
    /// <param name="source">The query to build on.</param>
    /// <param name="specification">The query specification to apply.</param>
    /// <param name="criteriaOnly">
    /// True to apply only what decides which items match, leaving out ordering, paging and loading
    /// options. This is the query a total count runs.
    /// </param>
    public virtual IQueryable<T> Evaluate<T>(IQueryable<T> source, QuerySpecification<T> specification, bool criteriaOnly = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);

        return Run(source, specification, criteriaOnly ? QueryEvaluationPhase.Criteria : QueryEvaluationPhase.Paging);
    }

    /// <summary>
    /// Applies a projected query specification to a source.
    /// </summary>
    /// <exception cref="InvalidOperationException">The specification has no projection.</exception>
    public virtual IQueryable<TResult> Evaluate<T, TResult>(IQueryable<T> source, QuerySpecification<T, TResult> specification)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(specification);
        specification.EnsureProjection();

        if (specification.ManySelector is not { } many)
            return Run(source, specification, QueryEvaluationPhase.Paging).Select(specification.Selector!);

        // Flattening comes before paging, so that a page holds that many results rather than the
        // results of that many parents. A keyset position was rejected by EnsureProjection.
        IQueryable<T> shaped = PagingStep.Seek(Run(source, specification, QueryEvaluationPhase.Shaping), specification);
        return PagingStep.Page(shaped.SelectMany(many), specification.SkipCount, specification.TakeCount);
    }

    private IQueryable<T> Run<T>(IQueryable<T> source, QuerySpecification<T> specification, QueryEvaluationPhase lastPhase)
    {
        foreach (IQueryEvaluationStep step in _steps)
        {
            // The steps are sorted by phase, so nothing after this one is wanted either.
            if (step.Phase > lastPhase)
                break;

            source = step.Apply(source, specification);
        }

        return source;
    }
}
