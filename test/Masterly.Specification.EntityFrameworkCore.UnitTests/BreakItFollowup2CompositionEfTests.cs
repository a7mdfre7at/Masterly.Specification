using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it follow-ups round 2, composition lane (FC9): a threshold guards a criterion that reads a get-only property
/// whose getter runs code, and leaves as written one that reads a mapped property, also a property with a setter whose
/// getter runs code (Entity Framework's lazy-loading pattern without proxies).
/// </summary>
public sealed class BreakItFollowup2CompositionEfTests : IDisposable
{
    public sealed class Member
    {
        private string? _mentor;

        public int Id { get; set; }
        public string Name { get; set; } = "";
        public int Rank { get; set; }

        // Mapped, through the backing field _mentor found by convention; the getter runs code, as a lazy loader does.
        public string? Mentor
        {
            get => Load(ref _mentor);
            set => _mentor = value;
        }

        // Not mapped: get-only and computed by code outside the framework.
        public bool IsSenior => IsAtLeast(Rank, 5);

        private static string? Load(ref string? field) => field;

        private static bool IsAtLeast(int rank, int level) => rank >= level;
    }

    public sealed class MemberContext(DbContextOptions<MemberContext> options) : DbContext(options)
    {
        public DbSet<Member> Members => Set<Member>();
    }

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<MemberContext> _options;

    public BreakItFollowup2CompositionEfTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<MemberContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options;

        using MemberContext setup = new(_options);
        setup.Database.EnsureCreated();
        setup.AddRange(
            new Member { Name = "A", Rank = 7, Mentor = "M" },
            new Member { Name = "B", Rank = 7 },
            new Member { Name = "C", Rank = 2, Mentor = "M" });
        setup.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    private static List<string> Run(MemberContext context, ISpecification<Member> specification) =>
        context.Members.Where(specification).Select(m => m.Name).ToList().Order().ToList();

    [Fact]
    public void Threshold_Over_Mapped_Properties_Should_Translate_Also_With_A_Getter_That_Runs_Code()
    {
        Scorecard<Member> scorecard = Scorecard.For<Member>()
            .Add(m => m.Rank > 5, 10, "Ranks high")
            .Add(m => m.Mentor != null, 5, "Mentored");

        using MemberContext context = new(_options);

        context.Model.FindEntityType(typeof(Member))!.FindProperty(nameof(Member.Mentor)).ShouldNotBeNull();
        scorecard.AtLeast(15).ToExpression().ToString().ShouldNotContain("Ask");
        Run(context, scorecard.AtLeast(15)).ShouldBe(["A"]);
        Run(context, scorecard.AtLeast(10)).ShouldBe(["A", "B"]);
    }

    // The computed property does not translate on its own either; in a threshold it is guarded, which fails as loudly.
    [Fact]
    public void Threshold_With_A_Criterion_On_A_Computed_Property_Should_Be_Guarded_And_Fail_Translation()
    {
        Scorecard<Member> scorecard = Scorecard.For<Member>()
            .Add(m => m.Rank > 5, 10, "Ranks high")
            .Add(m => m.IsSenior, 5, "Senior");
        ISpecification<Member> threshold = scorecard.AtLeast(15);

        using MemberContext context = new(_options);

        context.Model.FindEntityType(typeof(Member))!.FindProperty(nameof(Member.IsSenior)).ShouldBeNull();
        Should.Throw<InvalidOperationException>(() => Run(context, Spec.Where<Member>(m => m.IsSenior)));
        threshold.ToExpression().ToString().ShouldContain("Ask");
        Should.Throw<InvalidOperationException>(() => Run(context, threshold));

        // Evaluated in memory, the threshold answers as the score does.
        context.Members.AsEnumerable().Where(threshold.IsSatisfiedBy).Select(m => m.Name).Order().ToList().ShouldBe(["A", "B"]);
    }
}
