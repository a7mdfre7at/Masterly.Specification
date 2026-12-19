namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class ContextFactoryRepositoryBaseCoverageTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ContextFactory _factory;
    private readonly IRepository<Customer> _customers;

    public ContextFactoryRepositoryBaseCoverageTests()
    {
        _factory = new ContextFactory(_database);
        _customers = new FactoryRepository(_factory);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (ShopContext context in _factory.Created)
            context.Dispose();

        _database.Dispose();
    }

    private sealed class FactoryRepository(IDbContextFactory<ShopContext> factory) : ContextFactoryRepositoryBase<Customer, ShopContext>(factory);

    private sealed class ContextFactory(TestDatabase database) : IDbContextFactory<ShopContext>
    {
        public List<ShopContext> Created { get; } = [];

        public ShopContext CreateDbContext()
        {
            ShopContext context = database.CreateContext();
            Created.Add(context);
            return context;
        }
    }

    private static QuerySpecification<Customer> ActiveByName() =>
        Spec.Query<Customer>().Where(c => c.IsActive).OrderBy(c => c.Name);

    private static bool IsDisposed(DbContext context)
    {
        try
        {
            _ = context.Model;
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    [Fact]
    public void Constructor_Should_Reject_A_Null_Factory()
    {
        Should.Throw<ArgumentNullException>(() => new FactoryRepository(null!)).ParamName.ShouldBe("contextFactory");
    }

    [Fact]
    public async Task Reads_Should_Each_Use_A_Fresh_Context_That_Is_Disposed_Afterwards()
    {
        (await _customers.FirstOrDefaultAsync(ActiveByName(), Ct)).ShouldNotBeNull().Name.ShouldBe("100% Dave");
        (await _customers.FirstOrDefaultAsync(ActiveByName().Select(c => c.Age), Ct)).ShouldBe(41);
        (await _customers.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Name == "Bob"), Ct)).ShouldNotBeNull().Age.ShouldBe(17);
        (await _customers.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Name == "Eve").Select(c => c.Email), Ct)).ShouldBe("eve@sample.org");

        _factory.Created.Count.ShouldBe(4);
        _factory.Created.ShouldAllBe(context => IsDisposed(context));
    }

    [Fact]
    public async Task Lists_Counts_And_Pages_Should_Read_Through_The_Factory()
    {
        (await _customers.ListAsync(Ct)).Count.ShouldBe(5);
        (await _customers.ListAsync(ActiveByName().Select(c => c.Name), Ct)).ShouldBe(["100% Dave", "Alice", "Bob", "Eve"]);
        (await _customers.CountAsync(Ct)).ShouldBe(5);
        (await _customers.CountAsync(ActiveByName().Take(1), Ct)).ShouldBe(4);
        (await _customers.AnyAsync(Ct)).ShouldBeTrue();
        (await _customers.AnyAsync(Spec.Query<Customer>().Where(c => c.Age > 100), Ct)).ShouldBeFalse();

        PagedResult<string> page = await _customers.PageAsync(ActiveByName().Page(2, 3).Select(c => c.Name), Ct);

        page.Items.ShouldBe(["Eve"]);
        page.TotalCount.ShouldBe(4);
        page.PageNumber.ShouldBe(2);
        _factory.Created.Count.ShouldBe(7);
    }

    [Fact]
    public async Task Range_Writes_Should_Save_With_Their_Own_Context()
    {
        IReadOnlyList<Customer> added = await _customers.AddRangeAsync(
            [new Customer { Name = "Gina", Age = 20 }, new Customer { Name = "Hank", Age = 21 }], Ct);

        added.ShouldAllBe(customer => customer.Id > 0);

        foreach (Customer customer in added)
            customer.IsActive = true;

        (await _customers.UpdateRangeAsync(added, Ct)).ShouldBe(2);
        (await _customers.CountAsync(ActiveByName(), Ct)).ShouldBe(6);
        (await _customers.DeleteRangeAsync(added, Ct)).ShouldBe(2);
        (await _customers.CountAsync(Ct)).ShouldBe(5);
    }

    [Fact]
    public async Task DeleteRangeAsync_By_Specification_Should_Delete_In_The_Database()
    {
        (await _customers.DeleteRangeAsync(Spec.Query<Customer>().Where(c => !c.IsActive), Ct)).ShouldBe(1);
        (await _customers.CountAsync(Ct)).ShouldBe(4);
    }

    [Fact]
    public void AsAsyncEnumerable_Should_Reject_A_Null_Specification_Before_Streaming()
    {
        Should.Throw<ArgumentNullException>(() => _customers.AsAsyncEnumerable(null!)).ParamName.ShouldBe("specification");
        _factory.Created.ShouldBeEmpty();
    }

    [Fact]
    public async Task AsAsyncEnumerable_Should_Dispose_Its_Context_When_The_Caller_Stops_Early()
    {
        List<string> names = [];

        await foreach (Customer customer in _customers.AsAsyncEnumerable(ActiveByName()).WithCancellation(Ct))
        {
            names.Add(customer.Name);
            break;
        }

        names.ShouldBe(["100% Dave"]);
        IsDisposed(_factory.Created.ShouldHaveSingleItem()).ShouldBeTrue();
    }

    [Fact]
    public async Task AsAsyncEnumerable_Should_Stop_When_Cancelled_While_Streaming()
    {
        using CancellationTokenSource cancellation = new();
        List<string> names = [];

        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            await foreach (Customer customer in _customers.AsAsyncEnumerable(ActiveByName()).WithCancellation(cancellation.Token))
            {
                names.Add(customer.Name);
                await cancellation.CancelAsync();
            }
        });

        names.ShouldBe(["100% Dave"]);
        IsDisposed(_factory.Created.ShouldHaveSingleItem()).ShouldBeTrue();
    }
}
