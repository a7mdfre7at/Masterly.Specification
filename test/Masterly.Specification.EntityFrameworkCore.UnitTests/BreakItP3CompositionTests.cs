using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 3, area composition-p2-fixes: what the pass 2 fixes for shadowed parameters and for
/// null-safe string ordering still leave open, against SQLite.
/// </summary>
public sealed class BreakItP3CompositionTests : IDisposable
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
    private readonly TestDatabase _database = new();

    public BreakItP3CompositionTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<CategoryContext>().UseSqlite(_connection).Options;

        using CategoryContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(
            // "A" ranks high, its only child ranks low.
            new Category { Name = "A", Rank = 10, Children = [new() { Name = "A1", Rank = 1 }] },
            // "B" ranks high, so does its child "B1", and so does its grandchild "B11".
            new Category { Name = "B", Rank = 10, Children = [new() { Name = "B1", Rank = 7, Children = [new() { Name = "B11", Rank = 6 }] }] },
            // "C" ranks low but has a high-ranking child.
            new Category { Name = "C", Rank = 2, Children = [new() { Name = "C1", Rank = 9 }] });
        setup.SaveChanges();
    }

    public void Dispose()
    {
        _connection.Dispose();
        _database.Dispose();
    }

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

    private (List<string> InMemory, List<string> InSql) RunOnCustomers(ISpecification<Customer> specification)
    {
        using ShopContext context = _database.CreateContext();
        List<Customer> all = context.Customers.AsNoTracking().ToList();

        List<string> inMemory = all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
        List<string> inSql = context.Customers.Where(specification).Select(c => c.Name).ToList().Order().ToList();

        return (inMemory, inSql);
    }

    // ---- Finding 1 ----

    [Fact]
    public void Has_A_High_Ranking_Child_By_Property_Any_And_Ranks_High_Translates()
    {
        // Control: the operands in this order are translated.
        ISpecification<Category> hasHighChild =
            Property<Category>.For<IEnumerable<Category>>(c => c.Children).Any(HighRank.ToExpression());

        (List<string> inMemory, List<string> inSql) = Run(hasHighChild.And(HighRank));

        inMemory.ShouldBe(["B", "B1"]);
        inSql.ShouldBe(inMemory);
    }

    [Fact]
    public void Ranks_High_And_Has_A_High_Ranking_Child_By_Property_Any_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        ISpecification<Category> hasHighChild =
            Property<Category>.For<IEnumerable<Category>>(c => c.Children).Any(HighRank.ToExpression());

        (List<string> inMemory, List<string> inSql) = Run(HighRank.And(hasHighChild));

        inMemory.ShouldBe(["B", "B1"]);
        inSql.ShouldBe(inMemory);
    }

    [Fact]
    public void Ranks_High_And_All_Children_Rank_High_By_Property_All_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        ISpecification<Category> allChildrenHigh =
            Property<Category>.For<IEnumerable<Category>>(c => c.Children).All(HighRank.ToExpression());

        (List<string> inMemory, List<string> inSql) = Run(HighRank.And(allChildrenHigh));

        inMemory.ShouldBe(["B", "B1", "B11", "C1"]);
        inSql.ShouldBe(inMemory);
    }

    [Fact]
    public void Has_A_High_Ranking_Child_By_A_Shared_Expression_And_Ranks_High_Translates()
    {
        // Control: the operands in this order are translated.
        Expression<Func<Category, bool>> high = c => c.Rank > 5;
        ISpecification<Category> ranksHigh = Spec.Where(high);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(high));

        (List<string> inMemory, List<string> inSql) = Run(hasHighChild.And(ranksHigh));

        inMemory.ShouldBe(["B", "B1"]);
        inSql.ShouldBe(inMemory);
    }

    [Fact]
    public void Ranks_High_And_Has_A_High_Ranking_Child_By_A_Shared_Expression_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        // One reusable predicate, used for the entity itself and, the usual way with a query provider,
        // for its children.
        Expression<Func<Category, bool>> high = c => c.Rank > 5;
        ISpecification<Category> ranksHigh = Spec.Where(high);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(high));

        (List<string> inMemory, List<string> inSql) = Run(ranksHigh.And(hasHighChild));

        inMemory.ShouldBe(["B", "B1"]);
        inSql.ShouldBe(inMemory);
    }

    // ---- Finding 2 ----

    [Fact]
    public void On_Applied_Once_With_A_Correlated_Selector_Translates()
    {
        // Control. "The first child that ranks no higher than its parent" ranks high.
        Expression<Func<Category, Category>> firstLowerChild = p => p.Children.OrderBy(c => c.Id).First(c => c.Rank <= p.Rank);

        using CategoryContext context = new(_options);
        context.Categories.Where(HighRank.On(firstLowerChild)).Select(c => c.Name).ToList().Order().ToList().ShouldBe(["B", "B1"]);
    }

    // ---- Finding 3 ----

    // ---- Finding 4 ----
}
