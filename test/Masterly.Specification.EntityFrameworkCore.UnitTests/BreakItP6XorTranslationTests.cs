using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: a Xor whose operand is larger than 256 expression nodes is now
/// <c>A != B</c> instead of <c>(A &amp;&amp; !B) || (!A &amp;&amp; B)</c>. In SQL the two are not the same
/// when an operand is a comparison on a nullable column: Entity Framework Core gives <c>!=</c> C# null
/// semantics over the OPERANDS (a NULL operand "differs" from a false one), where the expanded form simply
/// yields NULL, which a WHERE drops. In memory a comparison with a null is false, never null.
/// </summary>
public sealed class BreakItP6XorTranslationTests : IDisposable
{
    public sealed class Reading
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int? Score { get; set; }
    }

    private sealed class ReadingContext(DbContextOptions<ReadingContext> options) : DbContext(options)
    {
        public DbSet<Reading> Readings => Set<Reading>();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public BreakItP6XorTranslationTests()
    {
        _connection.Open();

        using ReadingContext context = CreateContext();
        context.Database.EnsureCreated();
        context.AddRange(
            new Reading { Name = "high", Score = 9 },
            new Reading { Name = "low", Score = 1 },
            new Reading { Name = "none", Score = null });
        context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private ReadingContext CreateContext() =>
        new(new DbContextOptionsBuilder<ReadingContext>().UseSqlite(_connection).Options);

    private static readonly ISpecification<Reading> ScoreAboveThree = Spec.Where<Reading>(r => r.Score > 3);

    // "Id is one of" a list of ids that match no row: false for every reading, so X.Xor(ScoreAboveThree)
    // must select exactly the readings ScoreAboveThree selects.
    private static ISpecification<Reading> IdIsOneOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(1000, count).Select(id => Spec.Where<Reading>(r => r.Id == id)).ToList());

    private List<string> InSql(ISpecification<Reading> specification)
    {
        using ReadingContext db = CreateContext();
        return db.Readings.Where(specification.ToExpression()).OrderBy(r => r.Id).Select(r => r.Name).ToList();
    }

    private List<string> InMemory(ISpecification<Reading> specification)
    {
        using ReadingContext db = CreateContext();
        return db.Readings.OrderBy(r => r.Id).ToList().Where(specification.IsSatisfiedBy).Select(r => r.Name).ToList();
    }

    // Control: with a short id list the Xor is the expanded form, and SQL agrees with memory.
    [Fact]
    public void Control_Xor_With_A_Small_Operand_Selects_The_Same_Rows_In_Sql_And_In_Memory()
    {
        ISpecification<Reading> xor = IdIsOneOf(5).Xor(ScoreAboveThree);

        InMemory(xor).ShouldBe(["high"]);
        InSql(xor).ShouldBe(["high"]);
    }

    // Control: a large Xor over columns that are not nullable translates and agrees with memory.
    [Fact]
    public void Control_Xor_With_A_Large_Operand_Over_Non_Nullable_Columns_Translates()
    {
        ISpecification<Reading> xor = IdIsOneOf(100).Xor(Spec.Where<Reading>(r => r.Name != "low"));

        InMemory(xor).ShouldBe(["high", "none"]);
        InSql(xor).ShouldBe(["high", "none"]);
    }

    // Control: what Xor built for these operands before pass 5, (A && !B) || (!A && B), written with And / Or / Not.
    [Fact]
    public void Control_The_Expanded_Form_With_The_Large_Operand_Selects_The_Same_Rows_In_Sql_And_In_Memory()
    {
        ISpecification<Reading> listed = IdIsOneOf(100);
        ISpecification<Reading> expanded = listed.And(ScoreAboveThree.Not()).Or(listed.Not().And(ScoreAboveThree));

        InMemory(expanded).ShouldBe(["high"]);
        InSql(expanded).ShouldBe(["high"]);
    }

    // The same Xor with a longer id list: nothing but the length of the list changed.
    [Fact]
    public void Xor_With_A_Large_Operand_Should_Select_The_Same_Rows_In_Sql_As_In_Memory()
    {
        ISpecification<Reading> xor = IdIsOneOf(100).Xor(ScoreAboveThree);

        InMemory(xor).ShouldBe(["high"]);
        InSql(xor).ShouldBe(["high"], "the reading with no score is selected in SQL: " + Sql(xor));
    }

    [Fact]
    public void Xor_Should_Select_The_Same_Rows_In_Sql_Whatever_The_Size_Of_Its_Operand()
    {
        InSql(IdIsOneOf(100).Xor(ScoreAboveThree)).ShouldBe(InSql(IdIsOneOf(5).Xor(ScoreAboveThree)));
    }

    // A chain: the first terms are expanded, the later ones are compared with !=.
    [Fact]
    public void Xor_Chain_Should_Select_The_Same_Rows_In_Sql_As_In_Memory()
    {
        ISpecification<Reading> chain = Spec.Where<Reading>(r => r.Id == 1000);
        for (int i = 1; i < 12; i++)
        {
            int id = 1000 + i;
            chain = chain.Xor(Spec.Where<Reading>(r => r.Id == id));
        }

        chain = chain.Xor(ScoreAboveThree);

        InMemory(chain).ShouldBe(["high"]);
        InSql(chain).ShouldBe(["high"]);
    }

    private string Sql(ISpecification<Reading> specification)
    {
        using ReadingContext db = CreateContext();
        string sql = db.Readings.Where(specification.ToExpression()).ToQueryString();
        return sql.Length <= 400 ? sql : sql[..150] + " ... " + sql[^250..];
    }
}
