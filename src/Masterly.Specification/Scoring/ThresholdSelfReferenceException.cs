namespace Masterly.Specification;

/// <summary>
/// Raised when a scorecard threshold is asked to evaluate an object it is already evaluating. One type for every
/// <see cref="Scorecard{T}"/>, so the innermost threshold evaluation catches it whatever its entity type, and the
/// criterion left out is the one that closes the cycle.
/// </summary>
internal sealed class ThresholdSelfReferenceException : Exception;
