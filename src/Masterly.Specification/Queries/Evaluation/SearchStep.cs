using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Applies the <c>LIKE</c> searches of a query specification.
/// </summary>
/// <remarks>
/// This step matches with <see cref="LikePattern"/>, which runs in memory. A provider package
/// derives from it and overrides <see cref="CreateLike"/> to emit the provider's own <c>LIKE</c>.
/// </remarks>
public class SearchStep : IQueryEvaluationStep
{
    private static readonly MethodInfo IsMatch =
        typeof(LikePattern).GetMethod(nameof(LikePattern.IsMatch), [typeof(string), typeof(string)])!;

    /// <summary>
    /// Creates the step.
    /// </summary>
    protected SearchStep()
    {
    }

    /// <summary>
    /// Gets the shared in-memory instance.
    /// </summary>
    public static SearchStep Instance { get; } = new();

    /// <inheritdoc />
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Criteria;

    /// <inheritdoc />
    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) =>
        BuildPredicate(specification.Searches) is { } predicate ? source.Where(predicate) : source;

    /// <summary>
    /// Combines searches into one predicate: alternatives within a group, every group required.
    /// Returns null when there is nothing to search for.
    /// </summary>
    public Expression<Func<T, bool>>? BuildPredicate<T>(IReadOnlyList<SearchCriterion<T>> searches)
    {
        ArgumentNullException.ThrowIfNull(searches);

        if (searches.Count == 0)
            return null;

        ParameterExpression item = Expression.Parameter(typeof(T), "x");
        Expression? all = null;

        foreach (IGrouping<int, SearchCriterion<T>> group in searches.GroupBy(static search => search.Group))
        {
            Expression? any = null;

            foreach (SearchCriterion<T> search in group)
            {
                // The selector is rebound onto the shared parameter, so the result is one lambda
                // with no invocation in it, and the pattern is read through a member access so
                // that providers send it as a parameter.
                Expression text = ExpressionParameterReplacer.Replace(search.Selector.Body, search.Selector.Parameters[0], item);
                Expression like = CreateLike(text, CapturedValue<string>.Read(search.Pattern));

                any = any is null ? like : Expression.OrElse(any, like);
            }

            all = all is null ? any! : Expression.AndAlso(all, any!);
        }

        return Expression.Lambda<Func<T, bool>>(all!, item);
    }

    /// <summary>
    /// Builds the expression that tests <paramref name="text"/> against <paramref name="pattern"/>.
    /// The pattern uses <see cref="LikePattern.EscapeCharacter"/> as its escape character.
    /// </summary>
    protected virtual Expression CreateLike(Expression text, Expression pattern) =>
        Expression.Call(IsMatch, text, pattern);
}
