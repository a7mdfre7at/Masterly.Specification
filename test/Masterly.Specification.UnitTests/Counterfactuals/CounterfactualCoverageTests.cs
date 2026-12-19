using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class CounterfactualCoverageTests
{
    private sealed class Holder
    {
        public string City { get; init; } = "";
    }

    private sealed class Sample
    {
        public string? Name { get; init; }
        public int Age { get; init; }
        public long Big { get; init; }
        public short Small { get; init; }
        public sbyte Tiny { get; init; }
        public byte Octet { get; init; }
        public ushort Port { get; init; }
        public uint Count { get; init; }
        public ulong Huge { get; init; }
        public float Weight { get; init; }
        public double Ratio { get; init; }
        public int? Score { get; init; }
        public DateTime At { get; init; }
        public DateTimeOffset Stamp { get; init; }
        public DateOnly Day { get; init; }
        public TimeOnly Time { get; init; }
        public TimeSpan Span { get; init; }
        public List<string> Tags { get; init; } = [];
        public Holder? Holder { get; init; }
        public int Broken => throw new InvalidOperationException("Not readable.");

        public override string ToString() => Name ?? "?";
    }

    private static string BestOf(Expression<Func<Sample, bool>> predicate, Sample sample, Action<CounterfactualOptions<Sample>>? configure = null) =>
        Spec.Where(predicate).HowToSatisfy(sample, configure).Best?.ToString() ?? "<none>";

    private static object? BestValue(Expression<Func<Sample, bool>> predicate, Sample sample) =>
        Spec.Where(predicate).HowToSatisfy(sample).Best!.Changes.Single().To;

    private static string Fails() => throw new InvalidOperationException("Never evaluates.");

    private static ISpecification<TItem> SpecFor<TItem>(TItem _, Expression<Func<TItem, bool>> predicate) => Spec.Where(predicate);

    [Fact]
    public void Every_Integral_Type_Should_Step_To_The_Adjacent_Value()
    {
        Sample zero = new();

        BestOf(s => s.Big > 5L, zero).ShouldBe("Big: 0 -> 6");
        BestOf(s => s.Small >= 10, zero).ShouldBe("Small: 0 -> 10");
        BestOf(s => s.Tiny < -3, zero).ShouldBe("Tiny: 0 -> -4");
        BestOf(s => s.Octet > 200, zero).ShouldBe("Octet: 0 -> 201");
        BestOf(s => s.Port > 8080, zero).ShouldBe("Port: 0 -> 8081");
        BestOf(s => s.Count > 7, zero).ShouldBe("Count: 0 -> 8");
        BestOf(s => s.Huge > 9UL, zero).ShouldBe("Huge: 0 -> 10");
        BestOf(s => checked((int)s.Big) > 5, zero).ShouldBe("Big: 0 -> 6");
    }

    [Fact]
    public void Constants_Of_Another_Numeric_Type_Should_Be_Converted_To_The_Member_Type()
    {
        Sample zero = new();

        // Exactly representable: 5L becomes the int 5.
        BestOf(s => s.Age == 5L, zero).ShouldBe("Age: 0 -> 5");
        // Not representable: 17.5 brackets the boundary between 17 and 18.
        BestOf(s => s.Age > 17.5, zero).ShouldBe("Age: 0 -> 18");
        // Out of range: no short exceeds 100000, so there is nothing to propose.
        int limit = 100000;
        Spec.Where<Sample>(s => s.Small > limit).HowToSatisfy(zero).IsAchievable.ShouldBeFalse();
    }

    [Fact]
    public void Steps_Should_Stop_At_The_Limits_Of_A_Type()
    {
        Sample zero = new();

        BestOf(s => s.Age == int.MaxValue, zero).ShouldBe("Age: 0 -> 2147483647");
        BestOf(s => s.Huge != 0UL, zero).ShouldBe("Huge: 0 -> 1");
        BestOf(s => s.Ratio == double.PositiveInfinity, zero).ShouldBe("Ratio: 0 -> Infinity");
        BestValue(s => s.At == DateTime.MaxValue, zero).ShouldBe(DateTime.MaxValue);
        BestValue(s => s.Time == TimeOnly.MinValue, new Sample { Time = new TimeOnly(8, 0) }).ShouldBe(TimeOnly.MinValue);
        BestValue(s => s.Time == TimeOnly.MaxValue, zero).ShouldBe(TimeOnly.MaxValue);
    }

    [Fact]
    public void Floating_Point_Values_Should_Step_At_Their_Written_Precision()
    {
        Sample zero = new();

        BestOf(s => s.Weight > 0.5f, zero).ShouldBe("Weight: 0 -> 0.6");
        BestValue(s => s.Ratio > 1e-30, zero).ShouldBe(Math.BitIncrement(1e-30));
    }

    [Fact]
    public void Dates_And_Times_Should_Step_At_Their_Own_Granularity()
    {
        Sample sample = new()
        {
            Stamp = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Day = new DateOnly(2026, 6, 1),
            Time = new TimeOnly(8, 0)
        };

        BestOf(s => s.Stamp > new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), sample)
            .ShouldBe("Stamp: 2025-01-01T00:00:00+00:00 -> 2026-01-02T00:00:00+00:00");
        BestOf(s => s.At > new DateTime(2026, 1, 1, 8, 30, 0), sample).ShouldBe("At: 0001-01-01 -> 2026-01-01T08:30:01");
        BestValue(s => s.At > new DateTime(2026, 1, 1).AddTicks(5), sample).ShouldBe(new DateTime(2026, 1, 1).AddTicks(6));
        BestOf(s => s.Day < new DateOnly(2026, 1, 1), sample).ShouldBe("Day: 2026-06-01 -> 2025-12-31");
        BestOf(s => s.Time >= new TimeOnly(9, 0), sample).ShouldBe("Time: 08:00:00 -> 09:00:00");
        BestValue(s => s.Time > new TimeOnly(9, 0).Add(TimeSpan.FromTicks(1)), sample).ShouldBe(new TimeOnly(9, 0).Add(TimeSpan.FromTicks(2)));
        BestOf(s => s.Span > TimeSpan.FromMinutes(5), sample).ShouldBe("Span: 00:00:00 -> 00:05:01");
        BestValue(s => s.Span > TimeSpan.FromTicks(15), sample).ShouldBe(TimeSpan.FromTicks(16));
    }

    [Fact]
    public void A_Nullable_Read_Through_Value_Should_Be_The_Member_Itself()
    {
        BestOf(s => s.Score.HasValue && s.Score.Value >= 700, new Sample()).ShouldBe("Score: null -> 700");
    }

    [Fact]
    public void Members_That_Cannot_Be_Read_Should_Start_From_Null()
    {
        // The getter throws: the current value is unknown, and the replacement never calls it.
        BestOf(s => s.Broken > 5, new Sample()).ShouldBe("Broken: null -> 6");

        // The parent is null: the path is still changed as a whole.
        CounterfactualResult city = Spec.Where<Sample>(s => s.Holder!.City == "Paris").HowToSatisfy(new Sample());
        MemberChange change = city.Best!.Changes.Single();
        change.Member.ShouldBe("Holder.City");
        change.From.ShouldBeNull();
        change.To.ShouldBe("Paris");
    }

    [Fact]
    public void A_Specification_That_Throws_Should_Count_As_Not_Satisfied()
    {
        Sample nameless = new();
        ISpecification<Sample> longName = Spec.Where<Sample>(s => s.Name!.Length > 3);

        longName.HowToSatisfy(nameless).IsAchievable.ShouldBeFalse();
        longName.HowToSatisfy(nameless, o => o.Consider(s => s.Name, "Alfred")).Best!.ToString().ShouldBe("Name: null -> \"Alfred\"");
        Spec.Where<Sample>(s => s.Name == Fails()).HowToSatisfy(nameless).IsAchievable.ShouldBeFalse();
    }

    [Fact]
    public void Operands_That_Are_Not_Values_Should_Not_Become_Candidates()
    {
        // A lambda argument gives nothing to try for Tags, so only a considered value can help.
        ISpecification<Sample> vip = Spec.Where<Sample>(s => s.Tags.Any(t => t == "vip"));
        vip.HowToSatisfy(new Sample()).IsAchievable.ShouldBeFalse();
        vip.HowToSatisfy(new Sample(), o => o.Consider(s => s.Tags, new List<string> { "vip" })).IsAchievable.ShouldBeTrue();

        // Name.Length reads the parameter but is not a member path: Age gets no value from it,
        // while Name, which it is built on, can still move.
        BestOf(s => s.Age > s.Name!.Length, new Sample { Name = "abcd", Age = 1 }).ShouldBe("Name: \"abcd\" -> \"\" (for example)");
    }

    [Fact]
    public void Members_Of_A_Type_Without_A_Namespace_Should_Be_Changeable()
    {
        var sample = new { Age = 3 };

        SpecFor(sample, x => x.Age >= 5).HowToSatisfy(sample).Best!.ToString().ShouldBe("Age: 3 -> 5");
    }

    [Fact]
    public void Monotonic_Members_Should_Handle_Null_And_Values_That_Cannot_Be_Ordered()
    {
        // From null, any value counts as an increase.
        BestOf(s => s.Score >= 700, new Sample(), o => o.OnlyIncrease(s => s.Score)).ShouldBe("Score: null -> 700");

        // Null is never an increase.
        CounterfactualResult raise = Spec.Where<Sample>(s => s.Score == null || s.Score >= 700)
            .HowToSatisfy(new Sample { Score = 500 }, o => o.OnlyIncrease(s => s.Score));
        raise.Alternatives.ShouldAllBe(a => a.Changes[0].To != null);

        // A Holder has no order, so it can be changed freely but never "increased".
        Holder home = new() { City = "Paris" };
        ISpecification<Sample> livesAtHome = Spec.Where<Sample>(s => s.Holder == home);
        Sample elsewhere = new() { Holder = new Holder { City = "Lyon" } };

        livesAtHome.HowToSatisfy(elsewhere).Best!.Changes.Single().To.ShouldBeSameAs(home);
        livesAtHome.HowToSatisfy(elsewhere, o => o.OnlyIncrease(s => s.Holder)).IsAchievable.ShouldBeFalse();
    }

    private enum Level
    {
        Low,
        Mid,
        High
    }

    private sealed class Account
    {
        public decimal Balance;
        public double Ratio;
        public Level Level;
    }

    [Fact]
    public void Members_Read_Through_Fields_Should_Be_Changed_Like_Properties()
    {
        Account account = new() { Balance = 10m, Ratio = 0, Level = Level.Low };

        Spec.Where<Account>(a => a.Balance >= 100m).HowToSatisfy(account).Best!.ToString().ShouldBe("Balance: 10 -> 100");
        // A whole number written without a decimal point steps by one.
        Spec.Where<Account>(a => a.Ratio > 5.0).HowToSatisfy(account).Best!.ToString().ShouldBe("Ratio: 0 -> 6");
        // A fraction cannot be an enum value; the enum's own values are still tried.
        Spec.Where<Account>(a => (double)(int)a.Level > 1.5).HowToSatisfy(account).Best!.ToString().ShouldBe("Level: Level.Low -> Level.High");
    }

    [Fact]
    public void The_Result_Should_Read_As_A_List_Of_Alternatives()
    {
        ISpecification<Sample> adultOrScored = Spec.Where<Sample>(s => s.Age >= 18 || s.Score >= 700);

        CounterfactualResult result = adultOrScored.HowToSatisfy(new Sample { Age = 16, Score = 650 });

        result.ToString().ShouldBe("- Age: 16 -> 18" + Environment.NewLine + "- Score: 650 -> 700");
        result.IsAchievable.ShouldBeTrue();

        CounterfactualResult already = adultOrScored.HowToSatisfy(new Sample { Age = 30 });
        already.IsAlreadyAchieved.ShouldBeTrue();
        already.IsAchievable.ShouldBeTrue();
        already.IsExhaustive.ShouldBeTrue();
        already.Best.ShouldBeNull();
    }

    private sealed class Wide
    {
        public int F01 { get; init; }
        public int F02 { get; init; }
        public int F03 { get; init; }
        public int F04 { get; init; }
        public int F05 { get; init; }
        public int F06 { get; init; }
        public int F07 { get; init; }
        public int F08 { get; init; }
        public int F09 { get; init; }
        public int F10 { get; init; }
        public int F11 { get; init; }
        public int F12 { get; init; }
        public int F13 { get; init; }
        public int F14 { get; init; }
        public int F15 { get; init; }
        public int F16 { get; init; }
        public int F17 { get; init; }
        public int F18 { get; init; }
        public int F19 { get; init; }
        public int F20 { get; init; }
        public int Z { get; init; }
    }

    [Fact]
    public void The_Search_Should_Stop_At_Its_Budget_And_Say_So()
    {
        // Twenty members that each want 1, and one that can never be right: every combination of
        // up to six members is tried, which is far more than the budget allows.
        ParameterExpression w = Expression.Parameter(typeof(Wide), "w");
        Expression body = Expression.AndAlso(
            Expression.GreaterThan(Expression.Property(w, "Z"), Expression.Constant(10)),
            Expression.LessThan(Expression.Property(w, "Z"), Expression.Constant(5)));

        for (int i = 1; i <= 20; i++)
            body = Expression.AndAlso(Expression.Equal(Expression.Property(w, $"F{i:00}"), Expression.Constant(1)), body);

        ISpecification<Wide> impossible = Spec.Where(Expression.Lambda<Func<Wide, bool>>(body, w));

        CounterfactualResult result = impossible.HowToSatisfy(new Wide(), o => o.MaxChanges = 6);

        result.IsExhaustive.ShouldBeFalse();
        result.IsAchievable.ShouldBeFalse();
        result.Best.ShouldBeNull();
        result.MaxChanges.ShouldBe(6);
        result.ToString().ShouldBe("No change to at most 6 member(s) achieves the outcome. The search stopped before trying every combination.");
    }

    [Fact]
    public void A_Collection_Longer_Than_The_Items_Tried_Should_Not_Be_Exhaustive()
    {
        int[] allowed = [.. Enumerable.Range(100, 40)];

        CounterfactualResult result = Spec.Where<Sample>(s => allowed.Contains(s.Age)).HowToSatisfy(new Sample());

        result.IsAchievable.ShouldBeTrue();
        result.IsExhaustive.ShouldBeFalse();
    }

    [Fact]
    public void Null_Objects_Should_Be_Rejected_Or_Skipped()
    {
        ISpecification<Sample> adult = Spec.Where<Sample>(s => s.Age >= 18);

        Should.Throw<ArgumentNullException>(() => adult.HowToSatisfy(null!)).ParamName.ShouldBe("obj");
        Should.Throw<ArgumentNullException>(() => adult.HowToViolate(null!)).ParamName.ShouldBe("obj");
        Should.Throw<ArgumentNullException>(() => Policy.For<Sample>().Require(adult).HowToComply(null!)).ParamName.ShouldBe("obj");
        Should.Throw<ArgumentNullException>(() => ((Policy<Sample>)null!).HowToComply(new Sample())).ParamName.ShouldBe("policy");

        Sample?[] samples = [null, new Sample { Name = "Kid", Age = 17 }];
        samples.NearMisses(adult!).Select(n => n.ToString()).ShouldBe(["Kid: Age: 17 -> 18"]);
    }
}
