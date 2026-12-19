using System.Diagnostics.CodeAnalysis;

namespace Masterly.Specification;

/// <summary>
/// Entry point for fluent specification building.
/// </summary>
public static class Spec
{
    /// <summary>
    /// Creates a new specification builder for the specified type.
    /// </summary>
    /// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
    public static SpecificationBuilder<T> For<T>() => new();

    /// <summary>
    /// Creates a specification from a predicate expression.
    /// </summary>
    public static ISpecification<T> Where<T>(Expression<Func<T, bool>> predicate)
        => new ExpressionSpecification<T>(predicate);

    /// <summary>
    /// Creates a specification that always returns true.
    /// </summary>
    public static ISpecification<T> Any<T>() => new AnySpecification<T>();

    /// <summary>
    /// Creates a specification that always returns false.
    /// </summary>
    public static ISpecification<T> None<T>() => new NoneSpecification<T>();

    /// <summary>
    /// Builds a specification from a filter written as text, for example
    /// <c>Age &gt;= 18 and (Country == 'JO' or Name startswith 'A')</c>.
    /// </summary>
    /// <exception cref="SpecificationParseException">
    /// The text is not a valid filter, or it cannot be applied to <typeparamref name="T"/>.
    /// </exception>
    public static ISpecification<T> Parse<T>(string filter, SpecificationParseOptions? options = null)
        => FilterRule.Parse(filter).ToSpecification<T>(options);

    /// <summary>
    /// Attempts to build a specification from a filter written as text.
    /// </summary>
    /// <param name="filter">The filter text.</param>
    /// <param name="specification">The specification, when parsing succeeds.</param>
    /// <param name="error">A description of the problem, when parsing fails.</param>
    /// <param name="options">Options that control field access and comparison behaviour.</param>
    public static bool TryParse<T>(string filter, [NotNullWhen(true)] out ISpecification<T>? specification,
        [NotNullWhen(false)] out string? error, SpecificationParseOptions? options = null)
    {
        try
        {
            specification = Parse<T>(filter, options);
            error = null;
            return true;
        }
        catch (SpecificationParseException exception)
        {
            specification = null;
            error = exception.Message;
            return false;
        }
    }

    /// <summary>
    /// Builds a specification from filter JSON, for example
    /// <c>{"logic":"and","rules":[{"field":"Age","operator":"ge","value":18}]}</c>.
    /// </summary>
    /// <exception cref="SpecificationParseException">
    /// The JSON is malformed, or the filter cannot be applied to <typeparamref name="T"/>.
    /// </exception>
    public static ISpecification<T> FromJson<T>(string json, SpecificationParseOptions? options = null)
        => FilterRule.FromJson(json).ToSpecification<T>(options);

    /// <summary>
    /// Starts a query specification: a filter together with ordering, paging and an optional projection.
    /// </summary>
    public static QuerySpecification<T> Query<T>() => new();

    /// <summary>
    /// Creates a specification template with one input that is supplied later through
    /// <see cref="ParameterizedSpecification{T, TParam}.Bind(TParam)"/>.
    /// </summary>
    public static ParameterizedSpecification<T, TParam> Parameterized<T, TParam>(
        Expression<Func<T, TParam, bool>> expression)
        => new(expression);
}
