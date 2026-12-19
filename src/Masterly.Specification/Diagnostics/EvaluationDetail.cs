namespace Masterly.Specification;

/// <summary>
/// Details about a single condition evaluation.
/// </summary>
public class EvaluationDetail(string condition, bool passed, object? actualValue = null, object? expectedValue = null)
{
    /// <summary>The condition as readable text.</summary>
    public string Condition { get; } = condition;
    /// <summary>Whether the condition held.</summary>
    public bool Passed { get; } = passed;
    /// <summary>The value the condition read, or <c>null</c> when it was not captured.</summary>
    public object? ActualValue { get; } = actualValue;
    /// <summary>The value the condition compared with, or <c>null</c> when it was not captured.</summary>
    public object? ExpectedValue { get; } = expectedValue;

    public override string ToString()
    {
        string status = Passed ? "PASSED" : "FAILED";
        if (ActualValue is not null && !Passed)
            return $"{Condition}: {status} (actual: {ActualValue})";
        return $"{Condition}: {status}";
    }
}
