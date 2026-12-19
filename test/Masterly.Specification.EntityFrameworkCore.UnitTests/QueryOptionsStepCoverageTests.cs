using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class QueryOptionsStepCoverageTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public QueryOptionsStepCoverageTests()
    {
        _connection.Open();

        using AutoIncludeContext context = CreateContext();
        context.Database.EnsureCreated();
        context.Customers.Add(new Customer
        {
            Name = "Alice",
            IsActive = true,
            Orders = [new Order { Total = 10 }, new Order { Total = 20 }]
        });
        context.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    // A context that always loads a customer's orders unless a query opts out.
    private sealed class AutoIncludeContext(DbContextOptions<AutoIncludeContext> options) : DbContext(options)
    {
        public DbSet<Customer> Customers => Set<Customer>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Order>().HasOne(order => order.Customer).WithMany(customer => customer.Orders).IsRequired(false);
            modelBuilder.Entity<Customer>().Navigation(customer => customer.Orders).AutoInclude();
        }
    }

    private AutoIncludeContext CreateContext() =>
        new(new DbContextOptionsBuilder<AutoIncludeContext>().UseSqlite(_connection).Options);

    [Fact]
    public async Task IgnoreAutoIncludes_Should_Stop_Entity_Framework_Loading_Configured_Navigations()
    {
        using AutoIncludeContext context = CreateContext();

        Customer loaded = (await context.Customers.ToListAsync(Spec.Query<Customer>().AsNoTracking(), Ct)).ShouldHaveSingleItem();
        Customer bare = (await context.Customers.ToListAsync(Spec.Query<Customer>().AsNoTracking().IgnoreAutoIncludes(), Ct)).ShouldHaveSingleItem();

        loaded.Orders.Select(o => o.Total).Order().ShouldBe([10, 20]);
        bare.Orders.ShouldBeEmpty();
    }

    [Fact]
    public async Task IgnoreAutoIncludes_Should_Apply_To_A_Projected_Specification()
    {
        using AutoIncludeContext context = CreateContext();

        var query = Spec.Query<Customer>().AsNoTracking().IgnoreAutoIncludes().Select(c => c);

        (await context.Customers.ToListAsync(query, Ct)).ShouldHaveSingleItem().Orders.ShouldBeEmpty();
    }

    [Fact]
    public void Apply_Should_Leave_A_Query_Alone_When_No_Option_Is_Set()
    {
        using AutoIncludeContext context = CreateContext();
        IQueryable<Customer> source = context.Customers;

        QueryOptionsStep.Instance.Apply(source, Spec.Query<Customer>()).ShouldBeSameAs(source);
        QueryOptionsStep.Instance.Phase.ShouldBe(QueryEvaluationPhase.Shaping);
    }
}
