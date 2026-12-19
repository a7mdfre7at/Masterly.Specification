using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 4, area composition-p3-fixes: lambdas that reach the query provider by a route the
/// declaration detector in Compose does not read. Each "Control" has the operands in the order that never
/// redeclared; the test after it swaps them.
/// </summary>
public sealed class BreakItP4ComposeDetectorEfTests : IDisposable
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

    private sealed class Rules
    {
        public Expression<Func<Category, bool>> High { get; init; } = null!;
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CategoryContext> _options;

    public BreakItP4ComposeDetectorEfTests()
    {
        _connection.Open();
        // No shared service provider, so no test is answered from a query another test compiled.
        _options = new DbContextOptionsBuilder<CategoryContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using CategoryContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(
            new Category { Name = "A", Rank = 10, Children = [new() { Name = "A1", Rank = 1 }] },
            new Category { Name = "B", Rank = 10, Children = [new() { Name = "B1", Rank = 7, Children = [new() { Name = "B11", Rank = 6 }] }] },
            new Category { Name = "C", Rank = 2, Children = [new() { Name = "C1", Rank = 9 }] });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private List<string> InSql(ISpecification<Category> specification)
    {
        using CategoryContext context = new(_options);
        return context.Categories.Where(specification).Select(c => c.Name).ToList().Order().ToList();
    }

    private List<string> InMemory(ISpecification<Category> specification)
    {
        using CategoryContext context = new(_options);
        List<Category> all = context.Categories.ToList();
        return all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
    }

    // (A specification passed through its implicit conversion is not translated by EF in either order, so it is
    // not a case here.)

    // ---- 2. spec.ToExpression() written inside the lambda ----

    [Fact]
    public void Control_ToExpression_Call_Translates_When_It_Is_The_First_Operand()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(ranksHigh.ToExpression()));

        InMemory(hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
        InSql(hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
    }

    [Fact]
    public void ToExpression_Call_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(ranksHigh.ToExpression()));

        InMemory(ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
        InSql(ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    // ---- 3. a lambda held in a property ----

    [Fact]
    public void Control_Lambda_Read_From_A_Property_Translates_When_It_Is_The_First_Operand()
    {
        Rules rules = new() { High = c => c.Rank > 5 };
        ISpecification<Category> ranksHigh = Spec.Where(rules.High);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules.High));

        InMemory(hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
        InSql(hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
    }

    [Fact]
    public void Lambda_Read_From_A_Property_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        Rules rules = new() { High = c => c.Rank > 5 };
        ISpecification<Category> ranksHigh = Spec.Where(rules.High);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules.High));

        InMemory(ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
        InSql(ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    // ---- 4. a captured query that was itself filtered by the specification ----

    [Fact]
    public void Control_Captured_Query_Translates_When_It_Is_The_First_Operand()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        IQueryable<Category> highOnes = context.Categories.Where(ranksHigh);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => highOnes.Any(h => h.ParentId == c.Id));

        context.Categories.Where(hasHighChild.And(ranksHigh)).Select(c => c.Name).ToList().Order().ToList().ShouldBe(["B", "B1"]);
    }

    [Fact]
    public void Captured_Query_Filtered_By_The_Same_Specification_Should_Return_The_Right_Rows()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        IQueryable<Category> highOnes = context.Categories.Where(ranksHigh);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => highOnes.Any(h => h.ParentId == c.Id));

        context.Categories.Where(ranksHigh.And(hasHighChild)).Select(c => c.Name).ToList().Order().ToList().ShouldBe(["B", "B1"]);
    }

    // ---- 5. a lambda picked from an array ----

    [Fact]
    public void Control_Lambda_From_An_Array_Translates_When_It_Is_The_First_Operand()
    {
        Expression<Func<Category, bool>>[] rules = [c => c.Rank > 5];
        ISpecification<Category> ranksHigh = Spec.Where(rules[0]);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules[0]));

        InSql(hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
    }

    [Fact]
    public void Lambda_From_An_Array_Should_Return_The_Same_Rows_In_Sql_And_In_Memory()
    {
        Expression<Func<Category, bool>>[] rules = [c => c.Rank > 5];
        ISpecification<Category> ranksHigh = Spec.Where(rules[0]);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules[0]));

        InMemory(ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
        InSql(ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    // ---- 6. the fixed route, for reference: a lambda in a closure field ----

    [Fact]
    public void Reference_Lambda_In_A_Closure_Field_Is_Detected()
    {
        Expression<Func<Category, bool>> high = c => c.Rank > 5;
        ISpecification<Category> ranksHigh = Spec.Where(high);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(high));

        InSql(ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    // ---- 7. one Property builder used for the collection and for the predicate on its elements ----

    [Fact]
    public void Control_Has_Grandchildren_With_Two_Property_Builders_Translates()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> hasChildren = Property<Category>.For<IEnumerable<Category>>(c => c.Children).IsNotEmpty();
        ISpecification<Category> hasGrandchildren = Property<Category>.For<IEnumerable<Category>>(c => c.Children).Any(hasChildren.ToExpression());

        InMemory(ranksHigh.And(hasGrandchildren)).ShouldBe(["B"]);
        InSql(ranksHigh.And(hasGrandchildren)).ShouldBe(["B"]);
    }
}
