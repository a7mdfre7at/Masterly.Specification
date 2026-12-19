using System.Linq.Expressions;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class RepositoryTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;
    private readonly IRepository<Customer> _customers;

    public RepositoryTests()
    {
        _db = _database.CreateContext();
        _customers = new Repository<Customer>(_db);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class Repository<T>(ShopContext context) : RepositoryBase<T>(context)
        where T : class;

    private sealed class FactoryRepository<T>(IDbContextFactory<ShopContext> factory) : ContextFactoryRepositoryBase<T, ShopContext>(factory)
        where T : class;

    private sealed class ContextFactory(TestDatabase database) : IDbContextFactory<ShopContext>
    {
        public int Created { get; private set; }

        public ShopContext CreateDbContext()
        {
            Created++;
            return database.CreateContext();
        }
    }

    private sealed class GoldSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Tier == Tier.Gold;
    }

    private static QuerySpecification<Customer> ActiveByName() =>
        Spec.Query<Customer>().Where(c => c.IsActive).OrderBy(c => c.Name);

    [Fact]
    public async Task GetByIdAsync_Should_Find_By_Key()
    {
        (await _customers.GetByIdAsync(2, Ct)).ShouldNotBeNull().Name.ShouldBe("Bob");
        (await _customers.GetByIdAsync(99, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task ListAsync_Should_Return_What_The_Specification_Selects()
    {
        (await _customers.ListAsync(Ct)).Count.ShouldBe(5);
        (await _customers.ListAsync(ActiveByName().Take(2), Ct)).Select(c => c.Name).ShouldBe(["100% Dave", "Alice"]);
        (await _customers.ListAsync(ActiveByName().Select(c => c.Age), Ct)).ShouldBe([41, 34, 17, 29]);
    }

    [Fact]
    public async Task A_Plain_Specification_Should_Be_Accepted_Directly()
    {
        (await _customers.ListAsync(new GoldSpecification(), Ct)).Select(c => c.Name).Order().ShouldBe(["Alice", "Carol", "Eve"]);
        (await _customers.CountAsync(new GoldSpecification(), Ct)).ShouldBe(3);
        (await _customers.AnyAsync(Spec.Where<Customer>(c => c.Age > 90), Ct)).ShouldBeFalse();
        (await _customers.FirstOrDefaultAsync(Spec.Where<Customer>(c => c.Name == "Eve"), Ct)).ShouldNotBeNull();
    }

    [Fact]
    public async Task FirstOrDefaultAsync_And_SingleOrDefaultAsync_Should_Return_One_Result()
    {
        (await _customers.FirstOrDefaultAsync(ActiveByName(), Ct)).ShouldNotBeNull().Name.ShouldBe("100% Dave");
        (await _customers.FirstOrDefaultAsync(ActiveByName().Select(c => c.Name), Ct)).ShouldBe("100% Dave");
        (await _customers.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Name == "Eve"), Ct)).ShouldNotBeNull();
        (await _customers.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Name == "Nobody"), Ct)).ShouldBeNull();

        await Should.ThrowAsync<InvalidOperationException>(() => _customers.SingleOrDefaultAsync(ActiveByName(), Ct));
    }

    [Fact]
    public async Task CountAsync_And_AnyAsync_Should_Ignore_Paging()
    {
        var onePerPage = ActiveByName().Page(3, 1);

        (await _customers.CountAsync(onePerPage, Ct)).ShouldBe(4);
        (await _customers.AnyAsync(onePerPage, Ct)).ShouldBeTrue();
        (await _customers.CountAsync(Ct)).ShouldBe(5);
        (await _customers.AnyAsync(Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task PageAsync_Should_Return_The_Page_And_The_Total()
    {
        PagedResult<Customer> page = await _customers.PageAsync(ActiveByName().Page(2, 3), Ct);
        PagedResult<string> names = await _customers.PageAsync(ActiveByName().Page(1, 3).Select(c => c.Name), Ct);

        page.Items.Select(c => c.Name).ShouldBe(["Eve"]);
        page.TotalCount.ShouldBe(4);
        page.TotalPages.ShouldBe(2);
        names.Items.ShouldBe(["100% Dave", "Alice", "Bob"]);
        names.HasNextPage.ShouldBeTrue();
    }

    [Fact]
    public async Task AsAsyncEnumerable_Should_Stream_The_Results()
    {
        List<string> names = [];

        await foreach (Customer customer in _customers.AsAsyncEnumerable(ActiveByName()).WithCancellation(Ct))
            names.Add(customer.Name);

        names.ShouldBe(["100% Dave", "Alice", "Bob", "Eve"]);
    }

    [Fact]
    public async Task Add_Update_And_Delete_Should_Save()
    {
        Customer frank = await _customers.AddAsync(new Customer { Name = "Frank", Age = 45, IsActive = true }, Ct);
        frank.Id.ShouldBeGreaterThan(0);

        frank.Age = 46;
        (await _customers.UpdateAsync(frank, Ct)).ShouldBe(1);

        using (ShopContext other = _database.CreateContext())
            (await other.Customers.SingleAsync(c => c.Name == "Frank", Ct)).Age.ShouldBe(46);

        (await _customers.DeleteAsync(frank, Ct)).ShouldBe(1);
        (await _customers.GetByIdAsync(frank.Id, Ct)).ShouldBeNull();
    }

    [Fact]
    public async Task Range_Operations_Should_Save_Every_Entity()
    {
        IReadOnlyList<Customer> added = await _customers.AddRangeAsync(
            [new Customer { Name = "Gina", Age = 20 }, new Customer { Name = "Hank", Age = 21 }], Ct);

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
        int deleted = await _customers.DeleteRangeAsync(Spec.Query<Customer>().Where(c => !c.IsActive), Ct);

        deleted.ShouldBe(1);
        (await _customers.CountAsync(Ct)).ShouldBe(4);
        (await _customers.DeleteRangeAsync(Spec.Where<Customer>(c => c.Age < 18).And(Spec.Where<Customer>(c => c.Orders.Count == 0)), Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task A_Factory_Repository_Should_Use_A_Fresh_Context_Per_Operation()
    {
        var factory = new ContextFactory(_database);
        IRepository<Customer> customers = new FactoryRepository<Customer>(factory);

        Customer ivy = await customers.AddAsync(new Customer { Name = "Ivy", Age = 30, IsActive = true }, Ct);
        List<Customer> active = await customers.ListAsync(ActiveByName(), Ct);
        PagedResult<Customer> page = await customers.PageAsync(ActiveByName().Page(1, 2), Ct);

        ivy.Age = 31;
        await customers.UpdateAsync(ivy, Ct);

        List<string> streamed = [];
        await foreach (Customer customer in customers.AsAsyncEnumerable(ActiveByName().Take(2)).WithCancellation(Ct))
            streamed.Add(customer.Name);

        active.Count.ShouldBe(5);
        page.TotalCount.ShouldBe(5);
        streamed.ShouldBe(["100% Dave", "Alice"]);
        (await customers.GetByIdAsync(ivy.Id, Ct)).ShouldNotBeNull().Age.ShouldBe(31);
        (await customers.DeleteAsync(ivy, Ct)).ShouldBe(1);
        factory.Created.ShouldBe(7);
        (await customers.SaveChangesAsync(Ct)).ShouldBe(0);
    }
}
