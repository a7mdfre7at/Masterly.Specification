using System.Linq.Expressions;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Substitution seen from a database: subclasses of operators, the repository roles and cloned projections.
/// </summary>
public sealed class OperatorSubclassTranslationTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public OperatorSubclassTranslationTests()
    {
        _db = _database.CreateContext();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class Repository(ShopContext context) : RepositoryBase<Customer>(context);

    private sealed class FactoryRepository(IDbContextFactory<ShopContext> factory) : ContextFactoryRepositoryBase<Customer, ShopContext>(factory);

    private sealed class ContextFactory(TestDatabase database) : IDbContextFactory<ShopContext>
    {
        public ShopContext CreateDbContext() => database.CreateContext();
    }

    private static readonly ISpecification<Customer> Adult = Spec.Where<Customer>(c => c.Age >= 18);

    private static readonly ISpecification<Customer> Gold = Spec.Where<Customer>(c => c.Tier == Tier.Gold);

    private sealed class ActiveAdultGold() : AndSpecification<Customer>(Adult, Gold)
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18 && c.Tier == Tier.Gold && c.IsActive;
    }

    private sealed class WithEmail() : AtLeastSpecification<Customer>(1, Adult, Gold)
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Email != null;
    }

    [Theory]
    [InlineData(nameof(ActiveAdultGold), "Alice,Eve")]
    [InlineData(nameof(WithEmail), "100% Dave,Alice,Bob,Eve")]
    public async Task The_Database_Memory_And_A_Trace_Should_Agree_On_An_Overridden_Operator(string name, string expected)
    {
        ISpecification<Customer> specification = name == nameof(ActiveAdultGold) ? new ActiveAdultGold() : new WithEmail();
        List<Customer> all = await _db.Customers.ToListAsync(Ct);

        Names(await _db.Customers.Where(specification.ToExpression()).ToListAsync(Ct)).ShouldBe(expected);
        Names(all.Where(specification.IsSatisfiedBy)).ShouldBe(expected);
        Names(all.Where(c => specification.Trace(c).IsSatisfied)).ShouldBe(expected);

        static string Names(IEnumerable<Customer> customers) => string.Join(",", customers.Select(c => c.Name).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_Repositories_Should_Serve_Every_Role(bool factory)
    {
        IRepository<Customer> repository = factory ? new FactoryRepository(new ContextFactory(_database)) : new Repository(_db);
        IEntityFinder<Customer> finder = repository;
        IEntityLister<Customer> lister = repository;
        IEntityCounter<Customer> counter = repository;
        IWriteRepository<Customer> writer = repository;

        (await finder.GetByIdAsync(1, Ct)).ShouldNotBeNull().Name.ShouldBe("Alice");
        (await finder.SingleOrDefaultAsync(Spec.Where<Customer>(c => c.Name == "Bob"), Ct)).ShouldNotBeNull().Id.ShouldBe(2);
        (await lister.ListAsync(Gold, Ct)).Count.ShouldBe(3);
        (await counter.CountAsync(Adult, Ct)).ShouldBe(4);
        (await writer.DeleteRangeAsync(Spec.Where<Customer>(c => c.Name == "Carol"), Ct)).ShouldBe(1);
        (await counter.AnyAsync(Spec.Where<Customer>(c => c.Name == "Carol"), Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_Projected_Query_Cloned_Through_Its_Base_Type_Should_Still_Project()
    {
        QuerySpecification<Customer> query = Spec.Query<Customer>().Where(Gold).OrderBy(c => c.Name).Select(c => c.Name);

        var copy = (QuerySpecification<Customer, string>)query.Clone();

        (await _db.Customers.WithSpecification(copy).ToListAsync(Ct)).ShouldBe(["Alice", "Carol", "Eve"]);
    }
}
