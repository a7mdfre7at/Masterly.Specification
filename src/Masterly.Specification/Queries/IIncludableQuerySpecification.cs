namespace Masterly.Specification;

/// <summary>
/// A query specification that has just been told to include a navigation, so that
/// <c>ThenInclude</c> can continue from it.
/// </summary>
/// <remarks>
/// The interface exists for its variance: a navigation of type <c>List&lt;Order&gt;</c> must be
/// usable where <c>IEnumerable&lt;Order&gt;</c> is expected, which a class cannot offer.
/// </remarks>
/// <typeparam name="T">The type of the items being queried.</typeparam>
/// <typeparam name="TProperty">The type of the navigation that was included last.</typeparam>
public interface IIncludableQuerySpecification<T, out TProperty>
{
    /// <summary>
    /// Gets the query specification the include belongs to.
    /// </summary>
    QuerySpecification<T> Specification { get; }

    /// <summary>
    /// Gets the include that <c>ThenInclude</c> extends.
    /// </summary>
    ExpressionInclude Navigation { get; }
}
