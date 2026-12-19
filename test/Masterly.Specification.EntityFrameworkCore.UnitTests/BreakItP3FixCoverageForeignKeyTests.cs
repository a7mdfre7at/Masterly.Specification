using Microsoft.Data.Sqlite;
using Sales = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP3UpdateAttackTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Covers how UpdateAsync chooses between a foreign key and the navigation loaded with it.
/// </summary>
public sealed class BreakItP3FixCoverageForeignKeyTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<Sales.SalesContext> _options;

    public BreakItP3FixCoverageForeignKeyTests()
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

    private async Task<Sales.Order> LoadDetachedAsync()
    {
        await using Sales.SalesContext read = new(_options);
        return await read.Orders.AsNoTracking().Include(o => o.Customer).Include(o => o.Address!.Country).SingleAsync(o => o.Id == 1, Ct);
    }

    [Fact]
    public async Task UpdateAsync_Should_Throw_When_The_Foreign_Key_And_Its_Navigation_Were_Changed_To_Different_Rows()
    {
        Sales.Order order = await LoadDetachedAsync();
        order.CustomerId = 3;
        order.Customer = new Sales.Customer { Id = 2, Name = "Bob" };

        await using Sales.SalesContext write = new(_options);
        await Should.ThrowAsync<InvalidOperationException>(() => new Repository<Sales.Order>(write).UpdateAsync(order, Ct));
    }

    [Fact]
    public async Task UpdateAsync_Should_Accept_A_Foreign_Key_And_A_Navigation_Changed_To_The_Same_Row()
    {
        Sales.Order order = await LoadDetachedAsync();
        order.CustomerId = 3;
        order.Customer = new Sales.Customer { Id = 3, Name = "Cy" };

        await using (Sales.SalesContext write = new(_options))
            await new Repository<Sales.Order>(write).UpdateAsync(order, Ct);

        await using Sales.SalesContext check = new(_options);
        (await check.Orders.SingleAsync(o => o.Id == 1, Ct)).CustomerId.ShouldBe(3);
    }

    [Fact]
    public async Task UpdateAsync_Should_Keep_A_Shadow_Foreign_Key_Of_An_Owned_Entity_Loaded_With_Its_Principal()
    {
        Sales.Order order = await LoadDetachedAsync();
        order.Address.ShouldNotBeNull().Country.ShouldNotBeNull();
        order.Address.City = "Irbid";

        await using (Sales.SalesContext write = new(_options))
            await new Repository<Sales.Order>(write).UpdateAsync(order, Ct);

        await using Sales.SalesContext check = new(_options);
        (await check.Orders.Select(o => o.Address!.City).SingleAsync(Ct)).ShouldBe("Irbid");
        (await check.Orders.Select(o => EF.Property<int?>(o.Address!, "CountryId")).SingleAsync(Ct)).ShouldBe(7);
    }
}
