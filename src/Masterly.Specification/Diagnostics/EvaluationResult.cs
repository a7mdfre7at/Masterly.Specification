namespace Masterly.Specification;

/// <summary>
/// Contains detailed evaluation results with reasons for pass/fail.
/// </summary>
public class EvaluationResult(bool isSatisfied, IEnumerable<EvaluationDetail>? details)
{
    /// <summary>Whether the object satisfies the specification.</summary>
    public bool IsSatisfied { get; } = isSatisfied;
    /// <summary>The conditions that were evaluated, in order. Conditions that were not reached are left out.</summary>
    public IReadOnlyList<EvaluationDetail> Details { get; } = details?.ToList() ?? [];
    /// <summary><c>PASSED</c> or <c>FAILED</c>.</summary>
    public string Summary => IsSatisfied ? "PASSED" : "FAILED";

    /// <summary>Returns the text of every condition that did not hold.</summary>
    public IEnumerable<string> GetFailureReasons()
    {
        return Details.Where(static d => !d.Passed).Select(static d => d.ToString());
    }

    /// <summary>Returns the text of every condition that held.</summary>
    public IEnumerable<string> GetPassedConditions()
    {
        return Details.Where(static d => d.Passed).Select(static d => d.ToString());
    }
}
