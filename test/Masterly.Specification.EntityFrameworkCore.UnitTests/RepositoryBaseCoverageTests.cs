namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class RepositoryBaseCoverageTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;
    private readonly IRepository<Customer> _customers;

    public RepositoryBaseCoverageTests()
    {
        _db = _database.CreateContext();
        _customers = new Repository(_db);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class Repository(DbContext context, QueryEvaluator? evaluator = null) : RepositoryBase<Customer>(context, evaluator);

    private static QuerySpecification<Customer> ActiveByName() =>
        Spec.Query<Customer>().Where(c => c.IsActive).OrderBy(c => c.Name);

    [Fact]
    public void Constructor_Should_Reject_A_Null_Context()
    {
        Should.Throw<ArgumentNullException>(() => new Repository(null!)).ParamName.ShouldBe("context");
    }

    [Fact]
    public async Task FirstOrDefaultAsync_Should_Read_After_Post_Processing()
    {
        Customer? last = await _customers.FirstOrDefaultAsync(ActiveByName().PostProcess(items => items.Reverse()), Ct);
        string? shouted = await _customers.FirstOrDefaultAsync(
            ActiveByName().Select(c => c.Name).PostProcessResults(names => names.Select(name => name.ToUpperInvariant())), Ct);

        last.ShouldNotBeNull().Name.ShouldBe("Eve");
        shouted.ShouldBe("100% DAVE");
    }

    [Fact]
    public async Task SingleOrDefaultAsync_Should_Read_After_Post_Processing()
    {
        Customer? minor = await _customers.SingleOrDefaultAsync(ActiveByName().PostProcess(items => items.Where(c => c.Age < 18)), Ct);
        int age = await _customers.SingleOrDefaultAsync(
            ActiveByName().Select(c => c.Age).PostProcessResults(ages => ages.Where(a => a > 40)), Ct);

        minor.ShouldNotBeNull().Name.ShouldBe("Bob");
        age.ShouldBe(41);

        await Should.ThrowAsync<InvalidOperationException>(
            () => _customers.SingleOrDefaultAsync(ActiveByName().Select(c => c.Age).PostProcessResults(ages => ages), Ct));
    }

    [Fact]
    public async Task SingleOrDefaultAsync_Should_Project_In_The_Database()
    {
        (await _customers.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Name == "Eve").Select(c => c.Age), Ct)).ShouldBe(29);
        (await _customers.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Name == "Nobody").Select(c => c.Age), Ct)).ShouldBe(0);

        await Should.ThrowAsync<InvalidOperationException>(
            () => _customers.SingleOrDefaultAsync(ActiveByName().Select(c => c.Age), Ct));
    }

    [Fact]
    public async Task A_Custom_Evaluator_Should_Replace_The_Entity_Framework_Steps()
    {
        // The provider-neutral evaluator has no step for query filters, so the soft-deleted customer stays hidden.
        IRepository<Customer> neutral = new Repository(_db, QueryEvaluator.Default);
        var everyone = Spec.Query<Customer>().IgnoreQueryFilters();

        (await neutral.CountAsync(everyone, Ct)).ShouldBe(5);
        (await _customers.CountAsync(everyone, Ct)).ShouldBe(6);
    }

    [Fact]
    public async Task DeleteRangeAsync_By_Specification_Should_Load_And_Remove_On_A_Provider_That_Is_Not_Relational()
    {
        DbContextOptions<ShopContext> options = new DbContextOptionsBuilder<ShopContext>()
            .UseInMemoryDatabase($"{nameof(RepositoryBaseCoverageTests)}-{Guid.NewGuid()}")
            .Options;

        using (ShopContext seed = new(options))
        {
            seed.Customers.AddRange(
                new Customer { Name = "Ann", Age = 30, IsActive = true },
                new Customer { Name = "Ben", Age = 40, IsActive = false },
                new Customer { Name = "Cal", Age = 50, IsActive = false },
                new Customer { Name = "Dee", Age = 60, IsActive = false, IsDeleted = true });
            await seed.SaveChangesAsync(Ct);
        }

        using ShopContext context = new(options);
        IRepository<Customer> customers = new Repository(context);

        context.Database.IsRelational().ShouldBeFalse();

        // Ordering and paging are ignored, and the query filter still hides the soft-deleted customer.
        int deleted = await customers.DeleteRangeAsync(
            Spec.Query<Customer>().Where(c => !c.IsActive).OrderBy(c => c.Name).Take(1), Ct);

        deleted.ShouldBe(2);
        (await customers.ListAsync(Ct)).Select(c => c.Name).ShouldBe(["Ann"]);
        (await customers.CountAsync(Spec.Query<Customer>().IgnoreQueryFilters(), Ct)).ShouldBe(2);
    }
}
