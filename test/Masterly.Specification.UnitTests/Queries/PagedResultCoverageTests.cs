using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PagedResultCoverageTests
{
    [Fact]
    public void A_Page_Without_A_Size_Should_Have_No_Pages()
    {
        var page = new PagedResult<int>([], totalCount: 10, pageNumber: 1, pageSize: 0);

        page.TotalPages.ShouldBe(0);
        page.HasNextPage.ShouldBeFalse();
        page.HasPreviousPage.ShouldBeFalse();
    }

    [Fact]
    public void Constructor_Should_Reject_Null_Items()
    {
        Should.Throw<ArgumentNullException>(() => new PagedResult<int>(null!, 0, 1, 10)).ParamName.ShouldBe("items");
    }
}
