using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 7, area expression-building: one Property builder used for the collection and for the predicate
/// on its elements gives a lambda whose nested lambda declares the outer parameter; And / Or, On, Narrow and Widen
/// keep or trip over that.
/// </summary>
public sealed class BreakItP7OneBuilderShadowEfTests : IDisposable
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

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CategoryContext> _options;

    public BreakItP7OneBuilderShadowEfTests()
    {
        _connection.Open();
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

    // B -> B1 -> B11, built in memory: B has a grandchild, and B1's parent is B.
    private static (Category B, Category B1) Graph()
    {
        Category b11 = new() { Name = "B11", Rank = 6 };
        Category b1 = new() { Name = "B1", Rank = 7, Children = [b11] };
        Category b = new() { Name = "B", Rank = 10, Children = [b1] };
        b1.Parent = b;
        b11.Parent = b1;
        return (b, b1);
    }

    private List<string> InMemory(ISpecification<Category> specification)
    {
        using CategoryContext context = new(_options);
        List<Category> all = context.Categories.Include(c => c.Children).Include(c => c.Parent).ToList();
        return all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
    }

    [Fact]
    public void Control_Has_Grandchildren_With_Two_Property_Builders_Composes_Translates_And_Maps()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> hasChildren = Property<Category>.For<IEnumerable<Category>>(c => c.Children).IsNotEmpty();
        ISpecification<Category> hasGrandchildren = Property<Category>.For<IEnumerable<Category>>(c => c.Children).Any(hasChildren.ToExpression());

        InMemory(hasGrandchildren).ShouldBe(["B"]);
        InSql(hasGrandchildren).ShouldBe(["B"]);
        InSql(ranksHigh.And(hasGrandchildren)).ShouldBe(["B"]);
        InSql(hasChildren.And(hasGrandchildren)).ShouldBe(["B"]);

        (Category b, Category b1) = Graph();
        hasGrandchildren.IsSatisfiedBy(b).ShouldBeTrue();
        hasGrandchildren.On<Category, Category>(c => c.Parent!).IsSatisfiedBy(b1).ShouldBeTrue();
        hasGrandchildren.Narrow<Category, Category>().IsSatisfiedBy(b).ShouldBeTrue();
        hasGrandchildren.Widen<Category, Category>().IsSatisfiedBy(b).ShouldBeTrue();
    }

    [Fact]
    public void Has_Grandchildren_With_One_Property_Builder_Should_Translate()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        ISpecification<Category> hasChildren = children.IsNotEmpty();
        ISpecification<Category> hasGrandchildren = children.Any(hasChildren.ToExpression());

        InMemory(hasGrandchildren).ShouldBe(["B"]);
        InSql(hasGrandchildren).ShouldBe(["B"]);
    }

    [Fact]
    public void And_Over_Has_Grandchildren_With_One_Property_Builder_Should_Translate()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> hasChildren = children.IsNotEmpty();
        ISpecification<Category> hasGrandchildren = children.Any(hasChildren.ToExpression());

        InMemory(ranksHigh.And(hasGrandchildren)).ShouldBe(["B"]);
        InSql(ranksHigh.And(hasGrandchildren)).ShouldBe(["B"]);
    }

    [Fact]
    public void Has_Children_And_Has_Grandchildren_With_One_Property_Builder_Should_Translate()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        ISpecification<Category> hasChildren = children.IsNotEmpty();
        ISpecification<Category> hasGrandchildren = children.Any(hasChildren.ToExpression());

        InMemory(hasChildren.And(hasGrandchildren)).ShouldBe(["B"]);
        InSql(hasChildren.And(hasGrandchildren)).ShouldBe(["B"]);
    }

    [Fact]
    public void On_Over_Has_Grandchildren_With_One_Property_Builder_Should_Evaluate_In_Memory()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        ISpecification<Category> hasChildren = children.IsNotEmpty();
        ISpecification<Category> hasGrandchildren = children.Any(hasChildren.ToExpression());

        (Category b, Category b1) = Graph();
        hasGrandchildren.IsSatisfiedBy(b).ShouldBeTrue();
        hasGrandchildren.On<Category, Category>(c => c.Parent!).IsSatisfiedBy(b1).ShouldBeTrue();
    }

    [Fact]
    public void Narrow_Over_Has_Grandchildren_With_One_Property_Builder_Should_Evaluate_In_Memory()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        ISpecification<Category> hasChildren = children.IsNotEmpty();
        ISpecification<Category> hasGrandchildren = children.Any(hasChildren.ToExpression());

        (Category b, _) = Graph();
        hasGrandchildren.IsSatisfiedBy(b).ShouldBeTrue();
        hasGrandchildren.Narrow<Category, Category>().IsSatisfiedBy(b).ShouldBeTrue();
    }
}
