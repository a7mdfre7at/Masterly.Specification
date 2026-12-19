namespace Masterly.Specification;

/// <summary>
/// A page chosen by its number. The provider skips the pages before it.
/// </summary>
/// <param name="Number">The one-based page number.</param>
/// <param name="Size">The maximum number of items on the page.</param>
public readonly record struct OffsetPage(int Number, int Size);
