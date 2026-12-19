namespace Masterly.Specification;

/// <summary>
/// The stage of evaluation an <see cref="IQueryEvaluationStep"/> belongs to. Steps run in this order.
/// </summary>
public enum QueryEvaluationPhase
{
    /// <summary>Decides which items match. These are the only steps that run for a count.</summary>
    Criteria,

    /// <summary>Changes how the matching items are loaded or ordered, without changing which ones match.</summary>
    Shaping,

    /// <summary>Cuts the ordered result down to one page.</summary>
    Paging
}
