namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class SpecificationQueryableExtensionsCoverageTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public SpecificationQueryableExtensionsCoverageTests()
    {
        _db = _database.CreateContext();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    [Fact]
    public void WithSpecification_Should_Reject_A_Null_Specification()
    {
        Should.Throw<ArgumentNullException>(() => _db.Customers.WithSpecification((ISpecification<Customer>)null!))
            .ParamName.ShouldBe("specification");
    }

    [Fact]
    public async Task ToListAsync_Should_Post_Process_Projected_Results()
    {
        var ages = Spec.Query<Customer>().Where(c => c.IsActive).Select(c => c.Age).PostProcessResults(values => values.Order());

        (await _db.Customers.ToListAsync(ages, Ct)).ShouldBe([17, 29, 34, 41]);
    }

    [Fact]
    public async Task ToPagedResultAsync_Without_A_Page_Size_Should_Return_Everything_As_One_Page()
    {
        PagedResult<Customer> page = await _db.Customers.ToPagedResultAsync(Spec.Query<Customer>().Where(c => c.IsActive), Ct);

        page.Items.Count.ShouldBe(4);
        page.TotalCount.ShouldBe(4);
        page.PageNumber.ShouldBe(1);
        page.PageSize.ShouldBe(4);
        page.TotalPages.ShouldBe(1);
        page.HasNextPage.ShouldBeFalse();
    }

    [Fact]
    public async Task ToPagedResultAsync_Of_Nothing_Without_A_Page_Size_Should_Return_One_Empty_Page()
    {
        PagedResult<string> page = await _db.Customers.ToPagedResultAsync(
            Spec.Query<Customer>().Where(c => c.Age > 100).Select(c => c.Name), Ct);

        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(0);
        page.PageNumber.ShouldBe(1);
        page.PageSize.ShouldBe(1);
        page.TotalPages.ShouldBe(0);
    }

    [Fact]
    public async Task ToPagedResultAsync_With_SelectMany_And_Keyset_Paging_Should_Be_Rejected()
    {
        var orders = Spec.Query<Customer>().OrderBy(c => c.Id).Page(new KeysetPage(1, 2)).SelectMany(c => c.Orders);

        // The keyset position refers to customers while paging counts orders (BI-1.8).
        await Should.ThrowAsync<InvalidOperationException>(() => _db.Customers.ToPagedResultAsync(orders, Ct));
    }
}
