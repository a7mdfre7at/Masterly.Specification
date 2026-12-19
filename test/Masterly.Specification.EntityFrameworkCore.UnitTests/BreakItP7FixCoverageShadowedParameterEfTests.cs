using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Covers the fix for BI-7.27: a lambda nested in a specification that declares the parameter of the lambda it is
/// nested in. Property.Any / All no longer build that shape, and the parameter rewriters (On, Narrow, Widen, Bind,
/// And / Or) treat such a nested lambda as shadowing the parameter instead of rewriting its declaration.
/// </summary>
public sealed class BreakItP7FixCoverageShadowedParameterEfTests : IDisposable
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

    public BreakItP7FixCoverageShadowedParameterEfTests()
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

    private List<string> InMemory(ISpecification<Category> specification)
    {
        using CategoryContext context = new(_options);
        List<Category> all = context.Categories.Include(c => c.Children).ThenInclude(c => c.Children).Include(c => c.Parent).ToList();
        return all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
    }

    // p => p.Children.Any(p => p.Rank > 5) && p.Rank > 1, with the nested lambda declaring the outer p.
    private static Expression<Func<Category, bool>> Shadowed()
    {
        ParameterExpression p = Expression.Parameter(typeof(Category), "p");
        Expression<Func<Category, bool>> rankAboveFive = Expression.Lambda<Func<Category, bool>>(
            Expression.GreaterThan(Expression.Property(p, nameof(Category.Rank)), Expression.Constant(5)), p);
        Expression anyChild = Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(Category)],
            Expression.Property(p, nameof(Category.Children)), rankAboveFive);
        Expression rankAboveOne = Expression.GreaterThan(Expression.Property(p, nameof(Category.Rank)), Expression.Constant(1));
        return Expression.Lambda<Func<Category, bool>>(Expression.AndAlso(anyChild, rankAboveOne), p);
    }

    [Fact]
    public void All_With_One_Property_Builder_Should_Translate()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        ISpecification<Category> allChildrenHaveChildren = children.IsNotEmpty().And(children.All(children.IsNotEmpty().ToExpression()));

        InSql(children.All(children.IsNotEmpty().ToExpression())).ShouldBe(["A1", "B", "B11", "C1"]);
        InMemory(allChildrenHaveChildren).ShouldBe(["B"]);
        InSql(allChildrenHaveChildren).ShouldBe(["B"]);
    }

    [Fact]
    public void Any_With_A_Captured_Lambda_From_One_Property_Builder_Should_Translate()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        Expression<Func<Category, bool>> isLeaf = children.HasMaxCount(0).ToExpression();
        ISpecification<Category> hasLeafGrandchild = children.Any(x => x.Children.AsQueryable().Any(isLeaf));

        InMemory(hasLeafGrandchild).ShouldBe(["B"]);
        InSql(hasLeafGrandchild).ShouldBe(["B"]);
    }

    [Fact]
    public void Matches_With_A_Captured_Lambda_From_One_Property_Builder_Should_Translate()
    {
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For<IEnumerable<Category>>(c => c.Children);
        Expression<Func<Category, bool>> isLeaf = children.HasMaxCount(0).ToExpression();
        ISpecification<Category> hasLeafChild = children.Matches(cs => cs.AsQueryable().Any(isLeaf));

        InMemory(hasLeafChild).ShouldBe(["A", "B1", "C"]);
        InSql(hasLeafChild).ShouldBe(["A", "B1", "C"]);
    }

    [Fact]
    public void Matches_Over_A_Predicate_That_Redeclares_Its_Parameter_Should_Evaluate()
    {
        PropertySpecification<Category, Category> parent = Property<Category>.For<Category>(c => c.Parent!);
        ISpecification<Category> parentShadowed = Spec.Where<Category>(c => c.Parent != null).And(parent.Matches(Shadowed()));

        InMemory(parentShadowed).ShouldBe(["B1", "B11", "C1"]);
        InSql(parentShadowed).ShouldBe(["B1", "B11", "C1"]);
    }

    [Fact]
    public void ForAny_With_The_Selector_Of_The_Property_Builder_Should_Translate()
    {
        Expression<Func<Category, IEnumerable<Category>>> childrenOf = c => c.Children;
        PropertySpecification<Category, IEnumerable<Category>> children = Property<Category>.For(childrenOf);
        ISpecification<Category> hasLeafChild = children.Any(children.HasMaxCount(0).ToExpression());

        InMemory(hasLeafChild.ForAny(childrenOf)).ShouldBe(["B"]);
        InSql(hasLeafChild.ForAny(childrenOf)).ShouldBe(["B"]);
        InSql(hasLeafChild.ForNone(childrenOf)).ShouldBe(["A", "A1", "B1", "B11", "C", "C1"]);
    }

    [Fact]
    public void On_With_The_Selector_Of_The_Property_Builder_Should_Translate()
    {
        Expression<Func<Category, Category>> parentOf = c => c.Parent!;
        ISpecification<Category> parentRanksHigh = Property<Category>.For(parentOf).Matches(p => p.Rank > 5);
        ISpecification<Category> hasChildWithHighParent = Property<Category>.For<IEnumerable<Category>>(c => c.Children).Any(parentRanksHigh.ToExpression());
        ISpecification<Category> onParent = Spec.Where<Category>(c => c.Parent != null).And(hasChildWithHighParent.On(parentOf));

        InMemory(onParent).ShouldBe(["A1", "B1", "B11"]);
        InSql(onParent).ShouldBe(["A1", "B1", "B11"]);
        InSql(hasChildWithHighParent.On(parentOf)).ShouldBe(["A1", "B1", "B11"]);
    }

    [Fact]
    public void And_Over_A_Shadowed_Lambda_Should_Translate_And_Keep_The_Outer_Reads()
    {
        ISpecification<Category> shadowed = Spec.Where(Shadowed());
        ISpecification<Category> named = Spec.Where<Category>(c => c.Name != "Z");

        InMemory(named.And(shadowed)).ShouldBe(["B", "B1", "C"]);
        InSql(named.And(shadowed)).ShouldBe(["B", "B1", "C"]);
        InSql(named.Not().Or(shadowed)).ShouldBe(["B", "B1", "C"]);
    }

    [Fact]
    public void On_Narrow_And_Widen_Over_A_Shadowed_Lambda_Should_Evaluate()
    {
        ISpecification<Category> shadowed = Spec.Where(Shadowed());
        ISpecification<Category> parentShadowed = Spec.Where<Category>(c => c.Parent != null).And(shadowed.On<Category, Category>(c => c.Parent!));

        InMemory(parentShadowed).ShouldBe(["B1", "B11", "C1"]);
        InSql(parentShadowed).ShouldBe(["B1", "B11", "C1"]);
        InMemory(shadowed.Narrow<Category, Category>()).ShouldBe(["B", "B1", "C"]);
        InMemory(shadowed.Widen<Category, Category>()).ShouldBe(["B", "B1", "C"]);
    }

    [Fact]
    public void Bind_Over_A_Lambda_That_Redeclares_The_Bound_Parameter_Should_Evaluate()
    {
        // (c, x) => c.Rank > x.Rank && c.Children.Any(x => x.Rank > 5)
        ParameterExpression c = Expression.Parameter(typeof(Category), "c");
        ParameterExpression x = Expression.Parameter(typeof(Category), "x");
        Expression<Func<Category, bool>> rankAboveFive = Expression.Lambda<Func<Category, bool>>(
            Expression.GreaterThan(Expression.Property(x, nameof(Category.Rank)), Expression.Constant(5)), x);
        Expression body = Expression.AndAlso(
            Expression.GreaterThan(Expression.Property(c, nameof(Category.Rank)), Expression.Property(x, nameof(Category.Rank))),
            Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(Category)], Expression.Property(c, nameof(Category.Children)), rankAboveFive));
        ParameterizedSpecification<Category, Category> outranks = new(Expression.Lambda<Func<Category, Category, bool>>(body, c, x));

        InMemory(outranks.Bind(new Category { Rank = 3 })).ShouldBe(["B", "B1"]);
    }
}
