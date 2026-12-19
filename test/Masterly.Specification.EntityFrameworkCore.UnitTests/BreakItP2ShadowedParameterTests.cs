using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 2: a specification combined with itself quantified over a collection of the same type
/// produces a lambda whose nested lambda declares the outer parameter again. It runs in memory, but
/// Entity Framework Core cannot translate it.
/// </summary>
public sealed class BreakItP2ShadowedParameterTests : IDisposable
{
    public sealed class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Rank { get; set; }
        public int? ParentId { get; set; }
        public Category? Parent { get; set; }
        public List<Category> Children { get; set; } = [];
    }

    public sealed class CategoryContext(DbContextOptions<CategoryContext> options) : DbContext(options)
    {
        public DbSet<Category> Categories => Set<Category>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Category>().HasOne(c => c.Parent).WithMany(c => c.Children).HasForeignKey(c => c.ParentId);
        }
    }

    private static readonly ISpecification<Category> HighRank = Spec.Where<Category>(c => c.Rank > 5);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CategoryContext> _options;

    public BreakItP2ShadowedParameterTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<CategoryContext>().UseSqlite(_connection).Options;

        using CategoryContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(
            // "A" ranks high, its only child ranks low.
            new Category { Name = "A", Rank = 10, Children = [new() { Name = "A1", Rank = 1 }] },
            // "B" ranks high, so does its child "B1", and so does its grandchild "B11".
            new Category { Name = "B", Rank = 10, Children = [new() { Name = "B1", Rank = 7, Children = [new() { Name = "B11", Rank = 8 }] }] },
            // "C" ranks low but has a high-ranking child.
            new Category { Name = "C", Rank = 2, Children = [new() { Name = "C1", Rank = 9 }] });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private (List<string> InMemory, List<string> InSql) Run(ISpecification<Category> specification)
    {
        using CategoryContext context = new(_options);

        // Tracked, so that relationship fix-up fills every Children collection.
        List<Category> all = context.Categories.ToList();
        List<string> inMemory = all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();

        using CategoryContext queryContext = new(_options);
        List<string> inSql = queryContext.Categories.Where(specification).Select(c => c.Name).ToList().Order().ToList();

        return (inMemory, inSql);
    }

    [Fact]
    public void Has_A_High_Ranking_Child_And_Ranks_High_Translates()
    {
        // Control: the same rule with the operands in the other order is translated.
        (List<string> inMemory, List<string> inSql) = Run(HighRank.ForAny<Category, Category>(c => c.Children).And(HighRank));

        inMemory.ShouldBe(["B", "B1"]);
        inSql.ShouldBe(inMemory);
    }

    [Fact]
    public void Ranks_High_And_Has_A_High_Ranking_Child_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        (List<string> inMemory, List<string> inSql) = Run(HighRank.And(HighRank.ForAny<Category, Category>(c => c.Children)));

        inMemory.ShouldBe(["B", "B1"]);
        inSql.ShouldBe(inMemory);
    }

    [Fact]
    public void Has_A_High_Ranking_Grandchild_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        Expression<Func<Category, IEnumerable<Category>>> children = c => c.Children;

        (List<string> inMemory, List<string> inSql) = Run(HighRank.ForAny(children).ForAny(children));

        inMemory.ShouldBe(["B"]);
        inSql.ShouldBe(inMemory);
    }
}

/// <summary>
/// break-it pass 2: a comparison built by Property.For(...) on a nullable string treats null as the
/// smallest value in memory, while the SQL it becomes leaves the row out.
/// </summary>
public class BreakItP2NullComparisonTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void A_String_Comparison_Should_Return_The_Same_Rows_In_Sql_And_In_Memory_When_A_Value_Is_Null()
    {
        // Carol has no e-mail address.
        ISpecification<Customer> beforeM = Property<Customer>.For(c => c.Email).LessThan("m");

        using ShopContext context = _database.CreateContext();
        List<Customer> all = context.Customers.AsNoTracking().ToList();

        List<string> inMemory = all.Where(beforeM.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
        List<string> inSql = context.Customers.Where(beforeM).Select(c => c.Name).ToList().Order().ToList();

        inSql.ShouldBe(inMemory);
    }
}
