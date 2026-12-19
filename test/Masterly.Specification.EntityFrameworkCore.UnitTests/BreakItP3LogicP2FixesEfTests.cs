using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 3, area logic-p2-fixes. Each test states the expected behaviour; a failing test is a defect.
/// </summary>
public sealed class BreakItP3LogicP2FixesEfTests : IDisposable
{
    public sealed class Doc
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public byte[] Hash { get; set; } = [];
        public byte[]? OptionalHash { get; set; }
        public string[] Tags { get; set; } = [];
    }

    private sealed class DocContext(DbContextOptions<DocContext> options) : DbContext(options)
    {
        public DbSet<Doc> Docs => Set<Doc>();
    }

    private sealed class Holder
    {
        public int[]? Ids { get; set; }
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public BreakItP3LogicP2FixesEfTests()
    {
        _connection.Open();

        using DocContext context = CreateContext();
        context.Database.EnsureCreated();
        context.AddRange(
            new Doc { Name = "a", Hash = [1, 2, 3], OptionalHash = [9], Tags = ["x", "y"] },
            new Doc { Name = "b", Hash = [4, 5, 6], OptionalHash = null, Tags = ["z"] },
            new Doc { Name = "c", Hash = [], OptionalHash = [], Tags = [] });
        context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private DocContext CreateContext() =>
        new(new DbContextOptionsBuilder<DocContext>().UseSqlite(_connection).Options);

    // Control: the Enumerable form over a byte[] column, which is what the normaliser produced before
    // the null handling was added, translates on every provider version.
    [Fact]
    public void Control_Enumerable_SequenceEqual_Over_A_Binary_Column_Translates()
    {
        using DocContext db = CreateContext();
        byte[] wanted = [1, 2, 3];
        Expression<Func<Doc, bool>> plain = d => Enumerable.SequenceEqual(d.Hash, wanted);

        db.Docs.Where(plain).Select(d => d.Name).ToList().ShouldBe(["a"]);
    }

    // The natural way to write "this binary column equals these bytes" in current C#.
    [Fact]
    public void SequenceEqual_Over_A_Binary_Column_Should_Still_Translate()
    {
        using DocContext db = CreateContext();
        byte[] wanted = [1, 2, 3];
        ISpecification<Doc> spec = Spec.Where<Doc>(d => d.Hash.SequenceEqual(wanted));

        db.Docs.Where(spec.ToExpression()).Select(d => d.Name).ToList().ShouldBe(["a"]);
    }

    // The same through a specification class and the library's queryable extension.
    private sealed class HashIs(byte[] wanted) : Specification<Doc>
    {
        public override Expression<Func<Doc, bool>> ToExpression() => d => d.Hash.SequenceEqual(wanted);
    }

    [Fact]
    public void SequenceEqual_Over_A_Binary_Column_Should_Still_Translate_Through_The_Query_Evaluator()
    {
        using DocContext db = CreateContext();
        var query = Spec.Query<Doc>().Where(new HashIs([4, 5, 6])).OrderBy(d => d.Id);

        db.Docs.WithSpecification(query).Select(d => d.Name).ToList().ShouldBe(["b"]);
    }

    [Fact]
    public void Contains_Over_A_Primitive_Collection_Column_Should_Still_Translate()
    {
        using DocContext db = CreateContext();
        ISpecification<Doc> spec = Spec.Where<Doc>(d => d.Tags.Contains("z"));

        db.Docs.Where(spec.ToExpression()).Select(d => d.Name).ToList().ShouldBe(["b"]);
    }

    [Fact]
    public void Contains_Over_A_Nested_Captured_Array_Should_Still_Translate()
    {
        using DocContext db = CreateContext();
        Holder holder = new() { Ids = [1, 3] };
        ISpecification<Doc> spec = Spec.Where<Doc>(d => holder.Ids!.Contains(d.Id));

        db.Docs.Where(spec.ToExpression()).Select(d => d.Name).ToList().ShouldBe(["a", "c"]);
    }

    // Control: column against column in the Enumerable form the normaliser produced before.
    [Fact]
    public void Control_Enumerable_SequenceEqual_Between_Two_Binary_Columns_Translates()
    {
        using DocContext db = CreateContext();
        Expression<Func<Doc, bool>> plain = d => Enumerable.SequenceEqual(d.OptionalHash!, d.Hash);

        db.Docs.Where(plain).Select(d => d.Name).ToList().ShouldBe(["c"]);
    }

    [Fact]
    public void SequenceEqual_Between_Two_Binary_Columns_Should_Still_Translate()
    {
        using DocContext db = CreateContext();
        ISpecification<Doc> spec = Spec.Where<Doc>(d => d.OptionalHash!.SequenceEqual(d.Hash));

        db.Docs.Where(spec.ToExpression()).Select(d => d.Name).ToList().ShouldBe(["c"]);
    }

    // The library's own queryable extension, which normalises a class-based specification.
    [Fact]
    public void SequenceEqual_Over_A_Binary_Column_Should_Still_Translate_Through_Where()
    {
        using DocContext db = CreateContext();

        db.Docs.Where(new HashIs([1, 2, 3])).Select(d => d.Name).ToList().ShouldBe(["a"]);
    }

    // A correlated subquery materialised as an array before the membership test.
    [Fact]
    public void Control_Enumerable_Contains_Over_A_Subquery_Array_Translates()
    {
        using TestDatabase database = new();
        using ShopContext db = database.CreateContext();
        Expression<Func<Customer, bool>> plain = c => Enumerable.Contains(c.Orders.Select(o => o.Total).ToArray(), 60.0);

        db.Customers.Where(plain).Select(c => c.Name).ToList().ShouldBe(["Bob"]);
    }

    [Fact]
    public void Contains_Over_A_Subquery_Array_Should_Still_Translate()
    {
        using TestDatabase database = new();
        using ShopContext db = database.CreateContext();
        ISpecification<Customer> spec = Spec.Where<Customer>(c => c.Orders.Select(o => o.Total).ToArray().Contains(60.0));

        db.Customers.Where(spec.ToExpression()).Select(c => c.Name).ToList().ShouldBe(["Bob"]);
    }
}
