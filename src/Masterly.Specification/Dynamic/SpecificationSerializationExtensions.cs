using System.Diagnostics.CodeAnalysis;

namespace Masterly.Specification;

/// <summary>
/// Extension methods that convert specifications to filter rules, filter text and JSON.
/// </summary>
public static class SpecificationSerializationExtensions
{
    /// <summary>
    /// Converts the specification to a <see cref="FilterRule"/> that can be stored, sent to another
    /// process, and turned back into a specification.
    /// </summary>
    /// <exception cref="NotSupportedException">
    /// The specification contains a condition that has no filter rule equivalent, such as a method call
    /// other than the supported string and collection tests, a conversion that can change values (a narrowing
    /// cast, or a <see cref="float"/> member compared with a <see cref="double"/> it cannot hold exactly),
    /// a set with its own comparer, or a relative-time test that reads the clock.
    /// </exception>
    public static FilterRule ToFilterRule<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return FilterDecompiler.Decompile(specification.ToExpression());
    }

    /// <summary>
    /// Attempts to convert the specification to a <see cref="FilterRule"/>.
    /// </summary>
    /// <returns>False when the specification contains a condition with no filter rule equivalent.</returns>
    public static bool TryToFilterRule<T>(this ISpecification<T> specification, [NotNullWhen(true)] out FilterRule? rule)
    {
        try
        {
            rule = specification.ToFilterRule();
            return true;
        }
        catch (NotSupportedException)
        {
            rule = null;
            return false;
        }
    }

    /// <summary>
    /// Writes the specification in the text filter language accepted by <see cref="Spec.Parse{T}"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">The specification cannot be expressed as a filter.</exception>
    public static string ToFilterString<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return specification.ToFilterRule().ToString();
    }

    /// <summary>
    /// Writes the specification as filter JSON accepted by <see cref="Spec.FromJson{T}"/>.
    /// </summary>
    /// <exception cref="NotSupportedException">The specification cannot be expressed as a filter.</exception>
    public static string ToJson<T>(this ISpecification<T> specification, bool indented = false)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return specification.ToFilterRule().ToJson(indented);
    }
}
