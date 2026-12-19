namespace Masterly.Specification;

/// <summary>
/// A page chosen by position: the items that sort after a known key. The provider seeks straight
/// to it, so the cost does not grow with how deep the page is.
/// </summary>
/// <param name="After">
/// The sort key of the last item of the previous page, or null for the first page. When the sort key
/// can be null (a nullable value type, or a reference type not declared non-nullable), null is a key
/// like any other and the first page is a plain <c>Take</c>.
/// </param>
/// <param name="Size">The maximum number of items on the page.</param>
public readonly record struct KeysetPage(object? After, int Size);
