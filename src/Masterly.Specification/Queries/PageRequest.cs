namespace Masterly.Specification;

/// <summary>
/// Which page of a query is wanted: either an <see cref="OffsetPage"/> or a <see cref="KeysetPage"/>.
/// </summary>
/// <remarks>
/// It lets one method accept either style of paging. Both case types convert to it implicitly, and
/// a <c>switch</c> over it is complete when it handles the two of them.
/// </remarks>
public union PageRequest(OffsetPage, KeysetPage);
