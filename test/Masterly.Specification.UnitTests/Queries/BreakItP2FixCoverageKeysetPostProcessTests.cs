using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 2 fix (BI-2.18): a full keyset page still has a next page when post-processing drops an item.
/// </summary>
public class BreakItP2FixCoverageKeysetPostProcessTests
{
    private sealed class Row
    {
        public int Id { get; init; }
    }

    private static List<Row> Rows() => [.. Enumerable.Range(1, 5).Select(id => new Row { Id = id })];

    private static QuerySpecification<Row> Query() =>
        Spec.Query<Row>().OrderBy(r => r.Id).Page(new KeysetPage(1, 2)).PostProcess(rows => rows.Where(r => r.Id != 2));

    [Fact]
    public void In_Memory_Keyset_Page_Should_Claim_A_Next_Page_When_Post_Processing_Drops_An_Item()
    {
        PagedResult<Row> page = Query().ToPagedResult(Rows());

        page.Items.Select(r => r.Id).ShouldBe([3]);
        page.HasNextPage.ShouldBeTrue();
    }

    [Fact]
    public void Queryable_Keyset_Page_Should_Claim_A_Next_Page_When_Post_Processing_Drops_An_Item()
    {
        PagedResult<Row> page = Query().ToPagedResult(Rows().AsQueryable());

        page.Items.Select(r => r.Id).ShouldBe([3]);
        page.HasNextPage.ShouldBeTrue();
    }

    [Fact]
    public void Projected_Keyset_Page_Should_Claim_A_Next_Page_When_Post_Processing_Drops_An_Item()
    {
        PagedResult<int> page = Spec.Query<Row>().OrderBy(r => r.Id).Page(new KeysetPage(1, 2))
            .Select(r => r.Id).PostProcessResults(ids => ids.Where(id => id != 2))
            .ToPagedResult(Rows().AsQueryable());

        page.Items.ShouldBe([3]);
        page.HasNextPage.ShouldBeTrue();
    }
}
