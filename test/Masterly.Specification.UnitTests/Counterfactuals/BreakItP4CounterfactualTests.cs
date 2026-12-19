using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 4, area what-if-p3-fixes: proofs for the counterfactual engine.
public class BreakItP4CounterfactualTests
{
    private sealed class Thresholds
    {
        public int Min { get; set; }
        public int Low { get; set; }
        public int Mid { get; set; }
        public int High { get; set; }
    }

    private sealed class Plan
    {
        public DateTime Start { get; set; }
        public DateTime Review { get; set; }
        public DateTime Approval { get; set; }
        public DateTime End { get; set; }
    }

    private sealed class Item
    {
        public int A { get; set; }
        public int B { get; set; }
        public int C { get; set; }
        public int D { get; set; }
        public int E { get; set; }
        public int F { get; set; }
    }

    private sealed class Wide
    {
        public Int128 Big { get; set; }
        public UInt128 Count { get; set; }
        public Half Small { get; set; }
    }

    private sealed class Budget
    {
        public decimal Total { get; set; }
        public decimal Line1 { get; set; }
        public decimal Line2 { get; set; }
        public decimal Line3 { get; set; }
        public decimal Line4 { get; set; }
        public decimal Line5 { get; set; }
        public decimal Line6 { get; set; }
        public decimal Line7 { get; set; }
        public decimal Floor1 { get; set; }
        public decimal Floor2 { get; set; }
        public decimal Floor3 { get; set; }
        public decimal Floor4 { get; set; }
        public decimal Floor5 { get; set; }
        public decimal Floor6 { get; set; }
        public decimal Floor7 { get; set; }
    }

    private static string Outcome(CounterfactualResult result) => $"'{result}' with IsExhaustive = {result.IsExhaustive}";

    // ---- A: a chain that starts at a member that stays where it is comes one member short ----

    [Fact]
    public void A1_Three_Members_Should_Follow_A_Bounded_Member_That_Already_Holds()
    {
        // 10 <= Min < Low < Mid < High. Min is fine; the three others have to move above it.
        ISpecification<Thresholds> ordered = Spec.Where<Thresholds>(t => t.Min >= 10 && t.Min < t.Low && t.Low < t.Mid && t.Mid < t.High);
        ordered.IsSatisfiedBy(new Thresholds { Min = 10, Low = 11, Mid = 12, High = 13 }).ShouldBeTrue();

        // Three changes, the default limit.
        CounterfactualResult result = ordered.HowToSatisfy(new Thresholds { Min = 10, Low = 3, Mid = 2, High = 1 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'Low: 3 -> 11, Mid: 2 -> 12, High: 1 -> 13' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A1c_Control_The_Same_Three_Changes_Are_Found_When_Four_Are_Allowed()
    {
        ISpecification<Thresholds> ordered = Spec.Where<Thresholds>(t => t.Min >= 10 && t.Min < t.Low && t.Low < t.Mid && t.Mid < t.High);

        CounterfactualResult result = ordered.HowToSatisfy(new Thresholds { Min = 10, Low = 3, Mid = 2, High = 1 }, o => o.MaxChanges = 4);

        result.Best.ShouldNotBeNull(Outcome(result));
        result.Best.Changes.Count.ShouldBe(3, result.Best.ToString());
    }

    [Fact]
    public void A1b_Control_The_Same_Chain_Is_Found_When_The_Bounded_Member_Has_To_Move_Too()
    {
        ISpecification<Thresholds> ordered = Spec.Where<Thresholds>(t => t.Min >= 10 && t.Min < t.Low && t.Low < t.Mid && t.Mid < t.High);

        CounterfactualResult result = ordered.HowToSatisfy(new Thresholds { Min = 0, Low = 3, Mid = 2, High = 1 }, o => o.MaxChanges = 4);

        result.IsAchievable.ShouldBeTrue(Outcome(result));
    }

    [Fact]
    public void A2_Three_Dates_Should_Move_Past_A_Frozen_Start()
    {
        ISpecification<Plan> ordered = Spec.Where<Plan>(p => p.Start < p.Review && p.Review < p.Approval && p.Approval < p.End);
        Plan plan = new()
        {
            Start = new DateTime(2026, 5, 1), Review = new DateTime(2026, 3, 1), Approval = new DateTime(2026, 2, 1), End = new DateTime(2026, 1, 1)
        };
        ordered.IsSatisfiedBy(new Plan
        {
            Start = new DateTime(2026, 5, 1), Review = new DateTime(2026, 5, 2), Approval = new DateTime(2026, 5, 3), End = new DateTime(2026, 5, 4)
        }).ShouldBeTrue();

        // The start is fixed: three changes, the default limit.
        CounterfactualResult result = ordered.HowToSatisfy(plan, o => o.Freeze(p => p.Start));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'Review -> 05-02, Approval -> 05-03, End -> 05-04' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A3_Two_Members_Should_Follow_A_Member_That_Stays_When_Two_Changes_Are_Allowed()
    {
        // 13 <= B, D < B < C. D stays at 19, so B has to pass it and C has to pass B: two changes.
        ISpecification<Item> rule = Spec.Where<Item>(i => i.B >= 13 && i.C > i.B && i.B > i.D);
        rule.IsSatisfiedBy(new Item { B = 20, C = 21, D = 19 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Item { B = 4, C = 7, D = 19 }, o => o.MaxChanges = 2);

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'B: 4 -> 20, C: 7 -> 21' works, but the result is {Outcome(result)}");
    }

    // ---- B: a chain of six ----

    [Fact]
    public void B1b_Control_Five_Ordered_Members_Reach_A_Solution()
    {
        ISpecification<Item> rule = Spec.Where<Item>(i => i.A > i.B && i.B > i.C && i.C > i.D && i.D > i.E && i.E >= 10);

        rule.HowToSatisfy(new Item(), o => o.MaxChanges = 5).IsAchievable.ShouldBeTrue();
    }

    // ---- C: Int128, UInt128 and Half compared with a literal ----

    [Fact]
    public void C1_An_Int128_Member_Compared_With_A_Literal_Should_Be_Offered_The_Bound()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Big > 10);
        rule.IsSatisfiedBy(new Wide { Big = 11 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Big = 5 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Big: 5 -> 11' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void C1b_Control_The_Same_Bound_Held_In_An_Int128_Variable_Is_Found()
    {
        Int128 ten = 10;

        Spec.Where<Wide>(w => w.Big > ten).HowToSatisfy(new Wide { Big = 5 }).Best!.Changes[0].To.ShouldBe((Int128)11);
    }

    [Fact]
    public void C2_An_Int128_Member_Should_Be_Offered_A_Value_That_Violates_A_Literal_Bound()
    {
        CounterfactualResult result = Spec.Where<Wide>(w => w.Big < 10).HowToViolate(new Wide { Big = 5 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Big: 5 -> 10' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void C3_A_UInt128_Member_Compared_With_A_Literal_Should_Be_Offered_The_Bound()
    {
        CounterfactualResult result = Spec.Where<Wide>(w => w.Count >= 10u).HowToSatisfy(new Wide { Count = 5 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Count: 5 -> 10' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void C4_A_Half_Member_Compared_With_A_Converted_Literal_Should_Be_Offered_The_Bound()
    {
        CounterfactualResult result = Spec.Where<Wide>(w => w.Small >= (Half)0.5).HowToSatisfy(new Wide());

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Small: 0 -> 0.5' works, but the result is {Outcome(result)}");
    }

    // ---- D: values carried along the chains crowd the needed bound out of the 48 choices ----

    private static ISpecification<Budget> LinesWithinTotal() => Spec.Where<Budget>(b =>
        b.Line1 <= b.Total && b.Line2 <= b.Total && b.Line3 <= b.Total && b.Line4 <= b.Total
        && b.Line5 <= b.Total && b.Line6 <= b.Total && b.Line7 <= b.Total
        && b.Floor1 <= b.Line1 && b.Floor2 <= b.Line2 && b.Floor3 <= b.Line3 && b.Floor4 <= b.Line4
        && b.Floor5 <= b.Line5 && b.Floor6 <= b.Line6 && b.Floor7 <= b.Line7);

    private static Budget OverBudget() => new()
    {
        Total = 5m,
        Line1 = 107.25m, Line2 = 114.5m, Line3 = 121.75m, Line4 = 129m, Line5 = 136.25m, Line6 = 143.5m, Line7 = 150.75m,
        Floor1 = 10.5m, Floor2 = 20.5m, Floor3 = 30.5m, Floor4 = 40.5m, Floor5 = 50.5m, Floor6 = 60.5m, Floor7 = 70.5m
    };

    [Fact]
    public void D1b_Control_The_Same_Change_Is_Found_When_Fewer_Changes_Are_Allowed()
    {
        CounterfactualResult result = LinesWithinTotal().HowToSatisfy(OverBudget(), o => o.MaxChanges = 2);

        result.Best.ShouldNotBeNull(Outcome(result));
        result.Best.ToString().ShouldBe("Total: 5 -> 150.75");
    }

    // ---- E: a value considered for a member that is only read through its children ----

    private sealed class Tier
    {
        public string Name { get; set; } = "";
        public decimal MaxSpend { get; set; }

        public override string ToString() => Name;
    }

    private sealed class Customer
    {
        public Tier Tier { get; set; } = new();
        public decimal Spend { get; set; }
    }

    [Fact]
    public void E1_A_Considered_Parent_Should_Be_Tried_When_The_Rule_Only_Reads_Its_Child()
    {
        Tier silver = new() { Name = "Silver", MaxSpend = 500m };
        Tier gold = new() { Name = "Gold", MaxSpend = 5000m };
        ISpecification<Customer> withinTier = Spec.Where<Customer>(c => c.Spend <= c.Tier.MaxSpend);

        withinTier.IsSatisfiedBy(new Customer { Tier = gold, Spend = 600m }).ShouldBeTrue();

        // The spend has happened and a tier's limit is not the customer's to change: only the tier can move.
        CounterfactualResult result = withinTier.HowToSatisfy(
            new Customer { Tier = silver, Spend = 600m },
            o => o.Consider(c => c.Tier, gold).Freeze(c => c.Spend).Freeze(c => c.Tier.MaxSpend));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Tier: Silver -> Gold' works and was handed over, but the result is {Outcome(result)}");
    }

    [Fact]
    public void E1b_Control_The_Considered_Parent_Is_Tried_When_The_Rule_Also_Reads_It()
    {
        Tier silver = new() { Name = "Silver", MaxSpend = 500m };
        Tier gold = new() { Name = "Gold", MaxSpend = 5000m };
        ISpecification<Customer> withinTier = Spec.Where<Customer>(c => c.Tier != null && c.Spend <= c.Tier.MaxSpend);

        CounterfactualResult result = withinTier.HowToSatisfy(
            new Customer { Tier = silver, Spend = 600m },
            o => o.Consider(c => c.Tier, gold).Freeze(c => c.Spend).Freeze(c => c.Tier.MaxSpend));

        result.Best.ShouldNotBeNull(Outcome(result));
        result.Best.ToString().ShouldBe("Tier: Silver -> Gold");
    }
}
