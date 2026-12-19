using System.Numerics;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 6, area what-if-p5-fixes: proofs for the counterfactual engine. A failing test is a defect;
// a test named Control passes and shows the neighbouring case that works.
public class BreakItP6CounterfactualTests
{
    // A value object that converts implicitly to a number and has no comparison operators of its own.
    private readonly struct Quantity(int value)
    {
        public int Value { get; } = value;

        public static implicit operator int(Quantity quantity) => quantity.Value;

        public override string ToString() => Value.ToString();
    }

    private sealed class Line
    {
        public Quantity Ordered { get; set; }
        public Quantity Minimum { get; set; }
        public int Plain { get; set; }
        public int PlainMinimum { get; set; }
    }

    private sealed class Wide
    {
        public Int128 Big { get; set; }
        public int Small { get; set; }
        public long Long { get; set; }
        public long Quota { get; set; }
        public ulong Used { get; set; }
        public Int128 Limit { get; set; }
        public DateTime Opened { get; set; }
        public DateTime Closed { get; set; }
    }

    private sealed class Post
    {
        public DateTime Created { get; set; }
        public DateTimeOffset Published { get; set; }
    }

    private static string Outcome(CounterfactualResult result) => $"'{result}' with IsExhaustive = {result.IsExhaustive}";

    // ---- A: two members of one type compared through a conversion ----

    [Fact]
    public void A0_Control_Two_Int_Members_Are_Solved()
    {
        Spec.Where<Line>(l => l.Plain >= l.PlainMinimum).HowToSatisfy(new Line { Plain = 3, PlainMinimum = 5 }, o => o.Freeze(l => l.PlainMinimum))
            .Best!.ToString().ShouldBe("Plain: 3 -> 5");
    }

    [Fact]
    public void A1_Two_Value_Object_Members_Compared_Through_Their_Implicit_Conversion_Should_Be_Solved()
    {
        ISpecification<Line> rule = Spec.Where<Line>(l => l.Ordered >= l.Minimum);
        rule.IsSatisfiedBy(new Line { Ordered = new Quantity(5), Minimum = new Quantity(5) }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Line { Ordered = new Quantity(3), Minimum = new Quantity(5) }, o => o.Freeze(l => l.Minimum));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Ordered: 3 -> 5' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A2_A_Ulong_And_A_Long_Member_Compared_As_Int128_Should_Be_Solved()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => (Int128)w.Used >= (Int128)w.Quota);
        rule.IsSatisfiedBy(new Wide { Used = 5, Quota = 5 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Used = 3, Quota = 5 }, o => o.Freeze(w => w.Quota));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Used: 3 -> 5' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A3_Two_DateTime_Members_Compared_As_DateTimeOffset_Should_Be_Solved()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => (DateTimeOffset)w.Closed >= (DateTimeOffset)w.Opened);
        Wide wide = new() { Opened = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc), Closed = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc) };
        rule.IsSatisfiedBy(wide).ShouldBeFalse();

        CounterfactualResult result = rule.HowToSatisfy(wide, o => o.Freeze(w => w.Opened));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Closed -> 2026-03-02' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A4_Two_Long_Members_Compared_As_BigInteger_Should_Be_Solved()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => (BigInteger)w.Long >= (BigInteger)w.Quota);

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Long = 3, Quota = 5 }, o => o.Freeze(w => w.Quota));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Long: 3 -> 5' works, but the result is {Outcome(result)}");
    }

    // ---- B: the narrower side of a comparison between members of two types ----

    [Fact]
    public void B0_Control_The_Wider_Member_Is_Offered_The_Narrower_Members_Value()
    {
        Spec.Where<Wide>(w => w.Long > w.Limit).HowToSatisfy(new Wide { Long = -3, Limit = 7 }, o => o.Freeze(w => w.Long))
            .Best!.ToString().ShouldBe("Limit: 7 -> -4");
    }

    [Fact]
    public void B1_A_Long_Member_Compared_With_A_Frozen_Int128_Member_Should_Be_Solved()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Long > w.Limit);
        rule.IsSatisfiedBy(new Wide { Long = 8, Limit = 7 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Long = -3, Limit = 7 }, o => o.Freeze(w => w.Limit));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Long: -3 -> 8' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B2_An_Int_Member_Compared_With_A_Frozen_Int128_Member_Should_Be_Solved()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Big < w.Small);
        rule.IsSatisfiedBy(new Wide { Big = 7, Small = 8 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Big = 7, Small = -3 }, o => o.Freeze(w => w.Big));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Small: -3 -> 8' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B3_A_DateTime_Member_Compared_With_A_Frozen_DateTimeOffset_Member_Should_Be_Solved()
    {
        ISpecification<Post> rule = Spec.Where<Post>(p => p.Published >= p.Created);
        Post post = new()
        {
            Created = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc),
            Published = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)
        };

        CounterfactualResult result = rule.HowToSatisfy(post, o => o.Freeze(p => p.Published));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Created -> 2026-03-01' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B4_An_Int_Member_Compared_With_An_Int128_Value_Should_Be_Solved()
    {
        Int128 limit = 10;
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Small > limit);
        rule.IsSatisfiedBy(new Wide { Small = 11 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Small = 3 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Small: 3 -> 11' works, but the result is {Outcome(result)}");
    }
}
