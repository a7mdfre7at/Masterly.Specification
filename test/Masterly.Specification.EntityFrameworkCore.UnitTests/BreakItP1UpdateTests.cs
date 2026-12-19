namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 1: which rows UpdateAsync writes. A failing test is a defect.
/// </summary>
public sealed class BreakItP1UpdateTests : IDisposable
{
    private readonly TestDatabase _database = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private sealed class FactoryRepository<T>(IDbContextFactory<ShopContext> factory) : ContextFactoryRepositoryBase<T, ShopContext>(factory)
        where T : class;

    private sealed class ContextFactory(TestDatabase database) : IDbContextFactory<ShopContext>
    {
        public ShopContext CreateDbContext() => database.CreateContext();
    }

    [Fact]
    public async Task UpdateAsync_Should_Write_Only_The_Entity_It_Was_Given()
    {
        FactoryRepository<Order> orders = new(new ContextFactory(_database));

        // A screen loads an order together with its customer, to show the customer's name.
        Order order = (await orders.FirstOrDefaultAsync(
            Spec.Query<Order>().Where(o => o.Id == 1).Include(o => o.Customer), Ct)).ShouldNotBeNull();

        // Meanwhile someone else renames the customer.
        await using (ShopContext other = _database.CreateContext())
        {
            (await other.Customers.SingleAsync(c => c.Id == order.CustomerId, Ct)).Name = "Alice Cooper";
            await other.SaveChangesAsync(Ct);
        }

        // The screen changes the order only and saves the order.
        order.Total = 999;
        await orders.UpdateAsync(order, Ct);

        await using ShopContext check = _database.CreateContext();
        (await check.Orders.SingleAsync(o => o.Id == 1, Ct)).Total.ShouldBe(999);
        (await check.Customers.SingleAsync(c => c.Id == order.CustomerId, Ct)).Name.ShouldBe("Alice Cooper");
    }
}
