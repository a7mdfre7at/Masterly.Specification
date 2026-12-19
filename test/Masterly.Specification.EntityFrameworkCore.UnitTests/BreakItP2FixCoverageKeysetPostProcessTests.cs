namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2 fix (BI-2.18): the projected keyset page decides "last page" from the rows read.
/// </summary>
public sealed class BreakItP2FixCoverageKeysetPostProcessTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public BreakItP2FixCoverageKeysetPostProcessTests()
    {
        _db = _database.CreateContext();
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    [Fact]
    public async Task Projected_Full_Keyset_Page_Should_Claim_A_Next_Page_When_Post_Processing_Drops_An_Item()
    {
        QuerySpecification<Customer, int> query = Spec.Query<Customer>()
            .OrderBy(c => c.Id)
            .Page(new KeysetPage(After: 1, Size: 2))
            .Select(c => c.Id)
            .PostProcessResults(ids => ids.Where(id => id != 2));

        PagedResult<int> page = await _db.Customers.ToPagedResultAsync(query, TestContext.Current.CancellationToken);

        page.Items.ShouldBe([3]);
        page.HasNextPage.ShouldBeTrue();
    }
}
