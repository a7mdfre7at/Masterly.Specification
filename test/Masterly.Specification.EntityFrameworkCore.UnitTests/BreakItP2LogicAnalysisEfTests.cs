using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2, area logic-analysis. Each test states the expected behaviour; a failing test is a defect.
/// </summary>
public sealed class BreakItP2LogicAnalysisEfTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly List<string> _commands = [];

    public BreakItP2LogicAnalysisEfTests()
    {
        _connection.Open();

        using ShopContext context = CreateContext();
        context.Database.EnsureCreated();
        context.Add(new Customer { Name = "Alice", Age = 34, JoinedAt = new DateTime(2024, 1, 10) });
        context.SaveChanges();
        _commands.Clear();
    }

    public void Dispose() => _connection.Dispose();

    private ShopContext CreateContext() =>
        new(new DbContextOptionsBuilder<ShopContext>()
            .UseSqlite(_connection)
            .LogTo(message => _commands.Add(message), [RelationalEventId.CommandExecuted])
            .Options);

    // Describing a specification is a display operation; it must not query the database.
    [Fact]
    public void Describe_Should_Not_Run_A_Query_For_A_Captured_DbSet()
    {
        using ShopContext db = CreateContext();
        ISpecification<Order> spec = Spec.Where<Order>(o => db.Customers.Any(c => c.Id == o.CustomerId && c.Age >= 18));

        string text = spec.Describe();

        _commands.ShouldBeEmpty(text);
    }

    // Comparing two specifications must not load the tables they refer to.
    [Fact]
    public void Structural_Equality_Should_Not_Run_Queries_For_Captured_DbSets()
    {
        using ShopContext first = CreateContext();
        using ShopContext second = CreateContext();
        ISpecification<Order> a = Spec.Where<Order>(o => first.Customers.Any(c => c.Id == o.CustomerId));
        ISpecification<Order> b = Spec.Where<Order>(o => second.Customers.Any(c => c.Id == o.CustomerId));

        a.IsStructurallyEqualTo(b);

        _commands.ShouldBeEmpty();
    }
}
