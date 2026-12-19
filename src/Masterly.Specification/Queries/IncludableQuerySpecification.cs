namespace Masterly.Specification;

/// <summary>
/// The result of <see cref="QuerySpecification{T}.Include{TProperty}"/>. It is the same query
/// specification, seen with the type of the navigation just included, so the chain can continue
/// with <c>ThenInclude</c> or with any other query method.
/// </summary>
/// <typeparam name="T">The type of the items being queried.</typeparam>
/// <typeparam name="TProperty">The type of the navigation that was included last.</typeparam>
public sealed class IncludableQuerySpecification<T, TProperty> : QuerySpecification<T>, IIncludableQuerySpecification<T, TProperty>
{
    private readonly ExpressionInclude _navigation;

    internal IncludableQuerySpecification(QueryState<T> state, ExpressionInclude navigation)
        : base(state)
    {
        _navigation = navigation;
    }

    QuerySpecification<T> IIncludableQuerySpecification<T, TProperty>.Specification => this;

    ExpressionInclude IIncludableQuerySpecification<T, TProperty>.Navigation => _navigation;
}
