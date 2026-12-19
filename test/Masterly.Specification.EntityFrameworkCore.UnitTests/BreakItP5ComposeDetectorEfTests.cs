using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>break-it pass 5, area composition-p4-fixes: routes past the provider-value detector in Compose.</summary>
public sealed class BreakItP5ComposeDetectorEfTests : IDisposable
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
        public Expression<Func<Category, bool>> HighParent { get; init; } = null!;
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CategoryContext> _options;
    private readonly ITestOutputHelper _output;

    public BreakItP5ComposeDetectorEfTests(ITestOutputHelper output)
    {
        _output = output;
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

    private List<string> Run(CategoryContext context, ISpecification<Category> specification)
    {
        IQueryable<string> query = context.Categories.Where(specification).Select(c => c.Name);
        try
        {
            _output.WriteLine(query.ToQueryString());
        }
        catch (Exception exception)
        {
            _output.WriteLine("ToQueryString: " + exception.GetType().Name + ": " + exception.Message);
        }

        return query.ToList().Order().ToList();
    }

    // "High parent" = ranks high and has children, the second half asked through a captured query. That merge takes
    // the fresh-parameter path, so its parameter is one Compose owns.

    // ---- 1. the merged lambda held in a property ----
    [Fact]
    public void Control_Merged_Lambda_From_A_Property_Translates_When_It_Is_The_First_Operand()
    {
        using CategoryContext context = new(_options);
        IQueryable<Category> all = context.Categories;
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> isParent = Spec.Where<Category>(c => all.Any(k => k.ParentId == c.Id));
        Rules rules = new() { HighParent = ranksHigh.And(isParent).ToExpression() };
        ISpecification<Category> highParent = Spec.Where(rules.HighParent);
        ISpecification<Category> hasHighParentChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules.HighParent));

        Run(context, highParent).ShouldBe(["A", "B", "B1"]);
        Run(context, hasHighParentChild).ShouldBe(["B"]);
        Run(context, hasHighParentChild.And(highParent)).ShouldBe(["B"]);
    }

    [Fact]
    public void Merged_Lambda_From_A_Property_Should_Return_The_Right_Rows()
    {
        using CategoryContext context = new(_options);
        IQueryable<Category> all = context.Categories;
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> isParent = Spec.Where<Category>(c => all.Any(k => k.ParentId == c.Id));
        Rules rules = new() { HighParent = ranksHigh.And(isParent).ToExpression() };
        ISpecification<Category> highParent = Spec.Where(rules.HighParent);
        ISpecification<Category> hasHighParentChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules.HighParent));

        Run(context, highParent.And(hasHighParentChild)).ShouldBe(["B"]);
    }

    // ---- 2. the merged specification cached, and asked for its expression inside the lambda ----
    [Fact]
    public void Control_Cached_Merged_Specification_Translates_When_It_Is_The_First_Operand()
    {
        using CategoryContext context = new(_options);
        IQueryable<Category> all = context.Categories;
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> isParent = Spec.Where<Category>(c => all.Any(k => k.ParentId == c.Id));
        ISpecification<Category> highParent = ranksHigh.And(isParent).Cached();
        ISpecification<Category> hasHighParentChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(highParent.ToExpression()));

        Run(context, hasHighParentChild.And(highParent)).ShouldBe(["B"]);
    }

    [Fact]
    public void Cached_Merged_Specification_Should_Return_The_Right_Rows()
    {
        using CategoryContext context = new(_options);
        IQueryable<Category> all = context.Categories;
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> isParent = Spec.Where<Category>(c => all.Any(k => k.ParentId == c.Id));
        ISpecification<Category> highParent = ranksHigh.And(isParent).Cached();
        ISpecification<Category> hasHighParentChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(highParent.ToExpression()));

        Run(context, highParent.And(hasHighParentChild)).ShouldBe(["B"]);
    }

    // ---- 3. a captured query held in a variable typed IEnumerable<T> ----
    [Fact]
    public void Control_Captured_Enumerable_Query_Translates_When_It_Is_The_First_Operand()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        IEnumerable<Category> highOnes = context.Categories.Where(ranksHigh);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => highOnes.Any(h => h.ParentId == c.Id));

        Run(context, hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
    }

    [Fact]
    public void Captured_Enumerable_Query_Filtered_By_The_Same_Specification_Should_Return_The_Right_Rows()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        IEnumerable<Category> highOnes = context.Categories.Where(ranksHigh);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => highOnes.Any(h => h.ParentId == c.Id));

        Run(context, ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }
}
