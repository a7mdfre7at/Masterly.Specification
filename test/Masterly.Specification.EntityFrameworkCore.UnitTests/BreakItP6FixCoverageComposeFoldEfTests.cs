using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class BreakItP6FixCoverageComposeFoldEfTests : IDisposable
{
    public sealed class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Rank { get; set; }
    }

    public sealed class CategoryContext(DbContextOptions<CategoryContext> options) : DbContext(options)
    {
        public DbSet<Category> Categories => Set<Category>();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<CategoryContext> _options;

    public BreakItP6FixCoverageComposeFoldEfTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<CategoryContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using CategoryContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(new Category { Name = "A", Rank = 1 }, new Category { Name = "B", Rank = 5 }, new Category { Name = "C", Rank = 9 });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void A_Fold_Of_Operands_Passing_Queries_Should_Translate_Also_When_One_Passes_The_Fold_Back()
    {
        using CategoryContext context = new(_options);
        IQueryable<int> first = context.Categories.Where(c => c.Rank == 1).Select(c => c.Id);
        IQueryable<int> second = context.Categories.Where(c => c.Rank == 5).Select(c => c.Id);
        Expression<Func<Category, bool>> fold = c => first.Contains(c.Id);
        fold = fold.Or(c => second.Contains(c.Id));
        IQueryable<int> foldedIds = context.Categories.Where(fold).Select(c => c.Id);
        IQueryable<Category> all = context.Categories;

        Expression<Func<Category, bool>> chain = fold.Or(c => all.Any(o => o.Rank == 9 && o.Id == c.Id));
        Expression<Func<Category, bool>> passedBack = fold.And(c => foldedIds.Contains(c.Id));

        chain.Parameters[0].ShouldBeSameAs(fold.Parameters[0]);
        passedBack.Parameters[0].ShouldNotBeSameAs(fold.Parameters[0]);
        context.Categories.Where(chain).Select(c => c.Name).ToList().Order().ShouldBe(["A", "B", "C"]);
        context.Categories.Where(passedBack).Select(c => c.Name).ToList().Order().ShouldBe(["A", "B"]);
    }
}
