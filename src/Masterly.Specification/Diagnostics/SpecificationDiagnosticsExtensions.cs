using System.Text;

namespace Masterly.Specification;

/// <summary>
/// Extension methods for specification diagnostics.
/// </summary>
public static class SpecificationDiagnosticsExtensions
{
    /// <summary>
    /// Generates a human-readable explanation of the specification.
    /// </summary>
    public static string Explain<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return SpecificationExplainer.Explain(specification);
    }

    /// <summary>
    /// Evaluates the specification against an object and returns detailed results.
    /// </summary>
    public static EvaluationResult Evaluate<T>(this ISpecification<T> specification, T obj)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return SpecificationExplainer.Evaluate(specification, obj);
    }

    /// <summary>
    /// Gets a detailed breakdown of why the specification passed or failed.
    /// </summary>
    public static string GetDetailedResult<T>(this ISpecification<T> specification, T obj)
    {
        ArgumentNullException.ThrowIfNull(specification);

        EvaluationResult result = specification.Evaluate(obj);
        StringBuilder lines = new();
        lines.AppendLine($"Result: {result.Summary}");
        lines.AppendLine("Details:");
        foreach (EvaluationDetail detail in result.Details)
        {
            lines.AppendLine($"  - {detail}");
        }
        return lines.ToString();
    }
}
