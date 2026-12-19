using System.Linq.Expressions;
using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 7, scorecard-memoize: a criterion written against an interface (a generic rule constrained to it)
/// whose property the entity inherits from a base class. The criterion translates on its own; the scorecard's score
/// expression and its threshold throw while they are built.
/// </summary>
public sealed class BreakItP7ScorecardInterfaceEfTests : IDisposable
{
    public interface ISoftDeletable
    {
        bool IsDeleted { get; }
    }

    public abstract class EntityBase : ISoftDeletable
    {
        public int Id { get; set; }
        public bool IsDeleted { get; set; }
    }

    public sealed class Account : EntityBase
    {
        public string Name { get; set; } = "";
        public int Rank { get; set; }
    }

    public sealed class AccountContext(DbContextOptions<AccountContext> options) : DbContext(options)
    {
        public DbSet<Account> Accounts => Set<Account>();
    }

    private static Expression<Func<T, bool>> NotDeleted<T>() where T : ISoftDeletable
    {
        return x => !x.IsDeleted;
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<AccountContext> _options;

    public BreakItP7ScorecardInterfaceEfTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<AccountContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using AccountContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(
            new Account { Name = "A", Rank = 7 },
            new Account { Name = "B", Rank = 7, IsDeleted = true },
            new Account { Name = "C", Rank = 2 });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void Threshold_Over_An_Interface_Property_Inherited_From_A_Base_Class_Should_Translate()
    {
        Scorecard<Account> scorecard = Scorecard.For<Account>()
            .Add(a => a.Rank > 5, 10, "Ranks high")
            .Add(NotDeleted<Account>(), 5, "Live");
        ISpecification<Account> threshold = scorecard.AtLeast(15);

        using AccountContext context = new(_options);

        // The criterion translates on its own, and the threshold answers in memory.
        context.Accounts.Where(NotDeleted<Account>()).Select(a => a.Name).ToList().Order().ToList().ShouldBe(["A", "C"]);
        context.Accounts.AsEnumerable().Where(threshold.IsSatisfiedBy).Select(a => a.Name).ToList().ShouldBe(["A"]);

        context.Accounts.Where(threshold).Select(a => a.Name).ToList().ShouldBe(["A"]);
    }

    [Fact]
    public void Rank_Over_An_Interface_Property_Inherited_From_A_Base_Class_Should_Translate()
    {
        Scorecard<Account> scorecard = Scorecard.For<Account>()
            .Add(a => a.Rank > 5, 10, "Ranks high")
            .Add(NotDeleted<Account>(), 5, "Live");

        using AccountContext context = new(_options);

        scorecard.Rank(context.Accounts).Select(a => a.Name).First().ShouldBe("A");
    }
}
