using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>break-it pass 6, area composition-p5-fixes: routes past the provider-value detector in Compose, and the scorecard guard call in SQL.</summary>
public sealed class BreakItP6ComposeDetectorEfTests : IDisposable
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

    private sealed class Filter
    {
        public IEnumerable<Category> HighOnes { get; init; } = null!;
    }

    private sealed class User
    {
        public bool IsAdmin { get; init; }
    }

    // A class-based specification holding the query in a property typed IEnumerable<T>.
    private sealed class HasChildAmong(IEnumerable<Category> candidates) : Specification<Category>
    {
        public IEnumerable<Category> Candidates { get; } = candidates;

        public override Expression<Func<Category, bool>> ToExpression() => c => Candidates.Any(h => h.ParentId == c.Id);
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CategoryContext> _options;
    private readonly ITestOutputHelper _output;

    public BreakItP6ComposeDetectorEfTests(ITestOutputHelper output)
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

    // ---- 1. the BI-5.20 query, held in a property typed IEnumerable<T> instead of a local ----
    [Fact]
    public void Control_Enumerable_Query_In_A_Property_Translates_When_It_Is_The_First_Operand()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        Filter filter = new() { HighOnes = context.Categories.Where(ranksHigh) };
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => filter.HighOnes.Any(h => h.ParentId == c.Id));

        Run(context, hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
    }

    [Fact]
    public void Enumerable_Query_In_A_Property_Filtered_By_The_Same_Specification_Should_Return_The_Right_Rows()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        Filter filter = new() { HighOnes = context.Categories.Where(ranksHigh) };
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => filter.HighOnes.Any(h => h.ParentId == c.Id));

        Run(context, ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    [Fact]
    public void Enumerable_Query_In_A_Class_Based_Specification_Property_Should_Return_The_Right_Rows()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        ISpecification<Category> hasHighChild = new HasChildAmong(context.Categories.Where(ranksHigh));

        Run(context, hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
        Run(context, ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    // ---- 2. the same query in a local typed IQueryable<T>, used through a cast to IEnumerable<T> ----
    [Fact]
    public void Query_Cast_To_Enumerable_Filtered_By_The_Same_Specification_Should_Return_The_Right_Rows()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        IQueryable<Category> highOnes = context.Categories.Where(ranksHigh);
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => ((IEnumerable<Category>)highOnes).Any(h => h.ParentId == c.Id));

        Run(context, hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
        Run(context, ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    // ---- 3. a query returned by a method typed IEnumerable<T> ----
    private static IEnumerable<Category> HighOnes(CategoryContext context, ISpecification<Category> ranksHigh) => context.Categories.Where(ranksHigh);

    [Fact]
    public void Enumerable_Query_In_An_Array_Element_Filtered_By_The_Same_Specification_Should_Return_The_Right_Rows()
    {
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);

        using CategoryContext context = new(_options);
        IEnumerable<Category>[] sets = [HighOnes(context, ranksHigh)];
        ISpecification<Category> hasHighChild = Spec.Where<Category>(c => sets[0].Any(h => h.ParentId == c.Id));

        Run(context, hasHighChild.And(ranksHigh)).ShouldBe(["B", "B1"]);
        Run(context, ranksHigh.And(hasHighChild)).ShouldBe(["B", "B1"]);
    }

    // ---- 4. the scorecard guard call around a criterion that asks a specification about something else than the row ----
}
