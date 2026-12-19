namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2 (BI-1.8): through Entity Framework, a keyset position combined with SelectMany
/// is rejected, because the position addresses customers while paging counts their orders.
/// </summary>
public sealed class BreakItP2SeekSelectManyTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public BreakItP2SeekSelectManyTests()
    {
        _db = _database.CreateContext();
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Repository<T>(ShopContext context) : RepositoryBase<T>(context)
        where T : class;

    private static QuerySpecification<Customer, Order> SeekThenSelectMany() =>
        Spec.Query<Customer>().OrderBy(c => c.Id).Take(1).SeekAfter(0).SelectMany(c => c.Orders);

    private static QuerySpecification<Customer, Order> SelectManyThenSeek() =>
        Spec.Query<Customer>().OrderBy(c => c.Id).Take(1).SelectMany(c => c.Orders).SeekAfter(0);

    private static QuerySpecification<Customer, Order> SelectManyThenKeysetPage() =>
        Spec.Query<Customer>().OrderBy(c => c.Id).SelectMany(c => c.Orders).Page(new KeysetPage(1, 1));

    [Fact]
    public async Task ToListAsync_Should_Reject_Seek_Then_SelectMany()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => _db.Customers.ToListAsync(SeekThenSelectMany(), Ct));
    }

    [Fact]
    public async Task ToListAsync_Should_Reject_SelectMany_Then_Seek()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => _db.Customers.ToListAsync(SelectManyThenSeek(), Ct));
    }

    [Fact]
    public async Task ToPagedResultAsync_Should_Reject_Both_Orders()
    {
        await Should.ThrowAsync<InvalidOperationException>(() => _db.Customers.ToPagedResultAsync(SeekThenSelectMany(), Ct));
        await Should.ThrowAsync<InvalidOperationException>(() => _db.Customers.ToPagedResultAsync(SelectManyThenSeek(), Ct));
        await Should.ThrowAsync<InvalidOperationException>(() => _db.Customers.ToPagedResultAsync(SelectManyThenKeysetPage(), Ct));
    }

    [Fact]
    public void WithSpecification_Should_Reject_Both_Orders()
    {
        Should.Throw<InvalidOperationException>(() => _db.Customers.WithSpecification(SeekThenSelectMany()))
            .Message.ShouldContain("SelectMany");
        Should.Throw<InvalidOperationException>(() => _db.Customers.WithSpecification(SelectManyThenSeek()))
            .Message.ShouldContain("SelectMany");
    }

    [Fact]
    public async Task Repository_PageAsync_Should_Reject_Both_Orders()
    {
        Repository<Customer> repository = new(_db);

        await Should.ThrowAsync<InvalidOperationException>(() => repository.PageAsync(SeekThenSelectMany(), Ct));
        await Should.ThrowAsync<InvalidOperationException>(() => repository.ListAsync(SelectManyThenSeek(), Ct));
    }

    [Fact]
    public async Task Offset_Paging_With_SelectMany_Should_Keep_Working()
    {
        QuerySpecification<Customer, Order> query = Spec.Query<Customer>().OrderBy(c => c.Id).Skip(1).Take(2).SelectMany(c => c.Orders);

        List<Order> orders = await _db.Customers.ToListAsync(query, Ct);

        orders.Select(o => o.Total).ShouldBe([15, 60]);
    }
}
