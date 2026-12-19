using Microsoft.Data.Sqlite;
using Sales = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP3UpdateAttackTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Covers what an update refused because its foreign key and navigation both changed leaves on the context.
/// </summary>
public sealed class BreakItP4FixCoverageRefusedUpdateTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<Sales.SalesContext> _options;

    public BreakItP4FixCoverageRefusedUpdateTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<Sales.SalesContext>().UseSqlite(_connection).Options;

        using Sales.SalesContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Sales.Country { Id = 7, Name = "Jordan" });
        seed.Add(new Sales.Customer { Id = 1, Name = "Ann" });
        seed.Add(new Sales.Customer { Id = 2, Name = "Bob" });
        seed.Add(new Sales.Customer { Id = 3, Name = "Cy" });
        seed.Add(new Sales.Order
        {
            Id = 1, Title = "First", CustomerId = 1,
            Address = new Sales.Address { City = "Amman", Country = seed.Set<Sales.Country>().Local.Single() }
        });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    [Fact]
    public async Task UpdateAsync_That_Threw_Should_Not_Leave_The_Entity_Or_Its_Owned_Entities_Tracked()
    {
        Sales.Order order;
        await using (Sales.SalesContext read = new(_options))
            order = await read.Orders.AsNoTracking().Include(o => o.Customer).Include(o => o.Address!.Country).SingleAsync(o => o.Id == 1, Ct);

        order.Title = "Rejected";
        order.Address!.City = "Rejected";
        order.CustomerId = 3;
        order.Customer = new Sales.Customer { Id = 2, Name = "Bob" };

        await using (Sales.SalesContext write = new(_options))
        {
            await Should.ThrowAsync<InvalidOperationException>(() => new Repository<Sales.Order>(write).UpdateAsync(order, Ct));
            write.ChangeTracker.Entries().ShouldBeEmpty();
            await write.SaveChangesAsync(Ct);
        }

        await using Sales.SalesContext check = new(_options);
        Sales.Order saved = await check.Orders.AsNoTracking().SingleAsync(o => o.Id == 1, Ct);
        saved.Title.ShouldBe("First");
        saved.CustomerId.ShouldBe(1);
        saved.Address.ShouldNotBeNull().City.ShouldBe("Amman");
    }
}
