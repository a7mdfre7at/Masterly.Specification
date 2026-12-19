using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 7, area expression-building: a merged lambda (or a query filtered by it) passed back to And / Or
/// through an array element. Compose reads the element only to learn that it can be read, never walks what it
/// holds, and so keeps the merged lambda's own parameter although the element declares it.
/// </summary>
public sealed class BreakItP7ArrayElementPassedBackEfTests : IDisposable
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

    public BreakItP7ArrayElementPassedBackEfTests()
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

    private static List<string> Run(CategoryContext context, ISpecification<Category> specification)
    {
        return context.Categories.Where(specification).Select(c => c.Name).ToList().Order().ToList();
    }

    private static List<ParameterExpression> NestedDeclarations(Expression<Func<Category, bool>> lambda, object?[] values)
    {
        // The lambdas a provider inlines here: those written in place, plus the given values.
        Collector collector = new();
        collector.Visit(lambda.Body);
        foreach (object? value in values)
            collector.Visit(value is IQueryable query ? query.Expression : (Expression?)value);
        return collector.Parameters;
    }

    private sealed class Collector : ExpressionVisitor
    {
        public List<ParameterExpression> Parameters { get; } = [];

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            Parameters.AddRange(node.Parameters);
            return base.VisitLambda(node);
        }
    }

    // ---- control: the merged lambda held in a local (a closure field) ----
    [Fact]
    public void Control_Merged_Lambda_Passed_Back_From_A_Local_Returns_The_Right_Rows()
    {
        using CategoryContext context = new(_options);
        IQueryable<Category> all = context.Categories;
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> isParent = Spec.Where<Category>(c => all.Any(k => k.ParentId == c.Id));
        Expression<Func<Category, bool>> held = ranksHigh.And(isParent).ToExpression();
        ISpecification<Category> highParent = Spec.Where(held);
        ISpecification<Category> hasHighParentChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(held));

        Run(context, highParent).ShouldBe(["A", "B", "B1"]);
        Run(context, hasHighParentChild).ShouldBe(["B"]);
        Run(context, hasHighParentChild.And(highParent)).ShouldBe(["B"]);
        Run(context, highParent.And(hasHighParentChild)).ShouldBe(["B"]);
    }

    // ---- 1. the same merged lambda, held in an array element ----
    [Fact]
    public void Merged_Lambda_Passed_Back_From_An_Array_Element_Should_Not_Have_Its_Parameter_Redeclared()
    {
        using CategoryContext context = new(_options);
        IQueryable<Category> all = context.Categories;
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> isParent = Spec.Where<Category>(c => all.Any(k => k.ParentId == c.Id));
        Expression<Func<Category, bool>>[] rules = [ranksHigh.And(isParent).ToExpression()];
        ISpecification<Category> highParent = Spec.Where(rules[0]);
        ISpecification<Category> hasHighParentChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules[0]));

        Expression<Func<Category, bool>> combined = highParent.And(hasHighParentChild).ToExpression();

        // rules[0] is inlined by the provider beneath `combined`; it must not declare combined's parameter.
        NestedDeclarations(combined, [rules[0]]).ShouldNotContain(combined.Parameters[0]);
    }

    [Fact]
    public void Merged_Lambda_Passed_Back_From_An_Array_Element_Should_Return_The_Right_Rows()
    {
        using CategoryContext context = new(_options);
        IQueryable<Category> all = context.Categories;
        ISpecification<Category> ranksHigh = Spec.Where<Category>(c => c.Rank > 5);
        ISpecification<Category> isParent = Spec.Where<Category>(c => all.Any(k => k.ParentId == c.Id));
        Expression<Func<Category, bool>>[] rules = [ranksHigh.And(isParent).ToExpression()];
        ISpecification<Category> highParent = Spec.Where(rules[0]);
        ISpecification<Category> hasHighParentChild = Spec.Where<Category>(c => c.Children.AsQueryable().Any(rules[0]));

        // The operand order that never redeclared works ...
        Run(context, hasHighParentChild.And(highParent)).ShouldBe(["B"]);

        // ... and in memory both orders agree.
        List<Category> rows = context.Categories.Include(c => c.Children).ToList();
        rows.Where(highParent.And(hasHighParentChild).IsSatisfiedBy).Select(c => c.Name).Order().ToList().ShouldBe(["B"]);

        // The same rule with the operands swapped.
        Run(context, highParent.And(hasHighParentChild)).ShouldBe(["B"]);
    }

    // ---- 2. a query filtered by the fold, held in an array element ----
    [Fact]
    public void Control_Fold_Passed_Back_As_A_Query_From_A_Local_Returns_The_Right_Rows()
    {
        using CategoryContext context = new(_options);
        IQueryable<int> first = context.Categories.Where(c => c.Rank == 10).Select(c => c.Id);
        IQueryable<int> second = context.Categories.Where(c => c.Rank == 7).Select(c => c.Id);
        Expression<Func<Category, bool>> fold = c => first.Contains(c.Id);
        fold = fold.Or(c => second.Contains(c.Id));
        IQueryable<int> foldedIds = context.Categories.Where(fold).Select(c => c.Id);

        Expression<Func<Category, bool>> passedBack = fold.And(c => foldedIds.Contains(c.Id));

        context.Categories.Where(passedBack).Select(c => c.Name).ToList().Order().ToList().ShouldBe(["A", "B", "B1"]);
    }

    [Fact]
    public void Fold_Passed_Back_As_A_Query_From_An_Array_Element_Should_Return_The_Right_Rows()
    {
        using CategoryContext context = new(_options);
        IQueryable<int> first = context.Categories.Where(c => c.Rank == 10).Select(c => c.Id);
        IQueryable<int> second = context.Categories.Where(c => c.Rank == 7).Select(c => c.Id);
        Expression<Func<Category, bool>> fold = c => first.Contains(c.Id);
        fold = fold.Or(c => second.Contains(c.Id));
        IQueryable<int>[] sets = [context.Categories.Where(fold).Select(c => c.Id)];

        Expression<Func<Category, bool>> passedBack = fold.And(c => sets[0].Contains(c.Id));

        context.Categories.Where(passedBack).Select(c => c.Name).ToList().Order().ToList().ShouldBe(["A", "B", "B1"]);
    }

    [Fact]
    public void Fold_Passed_Back_As_A_Query_From_An_Array_Element_Should_Not_Have_Its_Parameter_Redeclared()
    {
        using CategoryContext context = new(_options);
        IQueryable<int> first = context.Categories.Where(c => c.Rank == 10).Select(c => c.Id);
        IQueryable<int> second = context.Categories.Where(c => c.Rank == 7).Select(c => c.Id);
        Expression<Func<Category, bool>> fold = c => first.Contains(c.Id);
        fold = fold.Or(c => second.Contains(c.Id));
        IQueryable<int>[] sets = [context.Categories.Where(fold).Select(c => c.Id)];

        Expression<Func<Category, bool>> passedBack = fold.And(c => sets[0].Contains(c.Id));

        NestedDeclarations(passedBack, [sets[0]]).ShouldNotContain(passedBack.Parameters[0]);
    }
}
