using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Covers the fix for BI-7.26: a chain nested on the right is now built by rebinding each small operand onto the rest's
/// parameter. It still translates to SQL and selects what the in-memory evaluation selects, with every operator, and
/// with an operand that passes a lambda as a value.
/// </summary>
public sealed class BreakItP7FixCoverageRightNestedEfTests : IDisposable
{
    public sealed class Item
    {
        public int Id { get; set; }
        public int Rank { get; set; }
        public List<Part> Parts { get; set; } = [];
    }

    public sealed class Part
    {
        public int Id { get; set; }
        public int Size { get; set; }
    }

    public sealed class ItemContext(DbContextOptions<ItemContext> options) : DbContext(options)
    {
        public DbSet<Item> Items => Set<Item>();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<ItemContext> _options;

    public BreakItP7FixCoverageRightNestedEfTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<ItemContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using ItemContext setup = new(_options);
        setup.Database.EnsureCreated();
        for (int i = 0; i < 64; i++)
            setup.Items.Add(new Item { Rank = i, Parts = i % 3 == 0 ? [new() { Size = i % 5 }] : [] });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private (List<int> Sql, List<int> Memory) Run(ISpecification<Item> specification)
    {
        using ItemContext context = new(_options);
        List<int> sql = context.Items.Where(specification).Select(i => i.Rank).ToList().Order().ToList();
        List<int> memory = context.Items.Include(i => i.Parts).ToList().Where(specification.IsSatisfiedBy).Select(i => i.Rank).Order().ToList();
        return (sql, memory);
    }

    private static ISpecification<Item> Bit(int bit) => Spec.Where<Item>(i => (i.Rank & (1 << bit)) != 0);

    [Fact]
    public void Right_Nested_Chain_Of_Every_Operator_Should_Translate_And_Agree_With_In_Memory()
    {
        ISpecification<Item> specification = Bit(0);
        for (int n = 0; n < 40; n++)
        {
            ISpecification<Item> leaf = Bit(n % 6);
            specification = (n % 10) switch
            {
                0 => leaf.And(specification),
                1 => leaf.Or(specification),
                2 => leaf.AndNot(specification),
                3 => leaf.Xor(specification),
                4 => leaf.Implies(specification),
                5 => leaf.Iff(specification),
                6 => leaf.Nand(specification),
                7 => leaf.Nor(specification),
                8 => specification.Not(),
                _ => specification.Named("n")
            };
        }

        (List<int> sql, List<int> memory) = Run(specification);

        sql.ShouldBe(memory);
        sql.ShouldNotBeEmpty();
        sql.Count.ShouldBeLessThan(64);
    }

    [Fact]
    public void Right_Nested_Chain_With_An_Operand_Passing_A_Lambda_Should_Translate()
    {
        Expression<Func<Part, bool>> large = p => p.Size > 1;
        ISpecification<Item> passesLambda = Spec.Where<Item>(i => i.Parts.AsQueryable().Any(large));
        ISpecification<Item> specification = Bit(0).Or(passesLambda.And(Bit(1).Or(Bit(2))));

        (List<int> sql, List<int> memory) = Run(specification);

        sql.ShouldBe(memory);
        sql.ShouldContain(12); // even, a part of size 2, bit 2 set
        sql.ShouldNotContain(6); // even, its only part has size 1
    }
}
