using System.Diagnostics;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 3, area what-if-p2-fixes: proofs for the counterfactual engine.
public class BreakItP3CounterfactualTests
{
    private sealed class Tier
    {
        public string Name { get; set; } = "";
        public decimal MinSpend { get; set; }
        public decimal MaxSpend { get; set; }

        public override string ToString() => Name;
    }

    private sealed class Customer
    {
        public Tier Tier { get; set; } = new();
        public Tier? Fallback { get; set; }
        public decimal Spend { get; set; }
        public decimal Budget { get; set; }
    }

    private sealed class Item
    {
        public char Grade { get; set; }
        public char MinGrade { get; set; }
        public float Weight { get; set; }
        public float? Tolerance { get; set; }
        public double Ratio { get; set; }
        public decimal Price { get; set; }
        public int A { get; set; }
        public int B { get; set; }
        public int C { get; set; }
        public int D { get; set; }
        public int E { get; set; }
        public int F { get; set; }
        public DateTime Start { get; set; }
        public DateTime Review { get; set; }
        public DateTime End { get; set; }
    }

    private static string Outcome(CounterfactualResult result) => $"'{result}' with IsExhaustive = {result.IsExhaustive}";

    private static void Apply(object target, Counterfactual alternative)
    {
        foreach (MemberChange change in alternative.Changes)
        {
            string[] names = change.Member.Split('.');
            object owner = target;

            for (int i = 0; i < names.Length - 1; i++)
                owner = owner.GetType().GetProperty(names[i])!.GetValue(owner)!;

            PropertyInfo property = owner.GetType().GetProperty(names[^1])!;
            property.SetValue(owner, change.To);
        }
    }

    // ---- A: a float member compared with a double constant is only offered whole numbers ----

    [Fact]
    public void A1_A_Float_Member_Compared_With_Double_Literals_Should_Be_Offered_A_Value_In_The_Range()
    {
        // The usual way to write it: the float is widened and compared with double literals.
        ISpecification<Item> plausible = Spec.Where<Item>(i => i.Weight >= 0.1 && i.Weight <= 0.9);
        plausible.IsSatisfiedBy(new Item { Weight = 0.5f }).ShouldBeTrue();

        CounterfactualResult result = plausible.HowToSatisfy(new Item { Weight = 5f });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"Weight: 5 -> 0.5 works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A2_A_Float_Member_Should_Be_Offered_A_Value_That_Violates_A_Double_Range()
    {
        // Violating "outside (0.25, 0.75)" means landing inside it.
        ISpecification<Item> outside = Spec.Where<Item>(i => i.Weight <= 0.25 || i.Weight >= 0.75);

        CounterfactualResult result = outside.HowToViolate(new Item { Weight = 0.9f });

        // Control: 0.25 and 0.75 are exact as a float, so their neighbours are offered.
        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"Weight: 0.9 -> 0.5 works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A3_A_Nullable_Float_Member_Compared_With_A_Captured_Double_Should_Be_Offered_The_Boundary()
    {
        double low = 0.1, high = 0.9;
        ISpecification<Item> plausible = Spec.Where<Item>(i => i.Tolerance >= low && i.Tolerance <= high);

        CounterfactualResult result = plausible.HowToSatisfy(new Item { Tolerance = 5f });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"Tolerance: 5 -> 0.5 works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A4_Control_The_Same_Range_With_Float_Literals_Is_Found()
    {
        ISpecification<Item> plausible = Spec.Where<Item>(i => i.Weight >= 0.1f && i.Weight <= 0.9f);

        plausible.HowToSatisfy(new Item { Weight = 5f }).IsAchievable.ShouldBeTrue();
    }

    // ---- B: the values tried for a peer are offered one level deep only ----

    [Fact]
    public void B1_Three_Ordered_Members_Should_Be_Able_To_Move_Together()
    {
        // 10 <= C < B < A.
        ISpecification<Item> rule = Spec.Where<Item>(i => i.A > i.B && i.B > i.C && i.C >= 10);
        rule.IsSatisfiedBy(new Item { A = 12, B = 11, C = 10 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Item { A = 5, B = 3, C = 1 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'A: 5 -> 12, B: 3 -> 11, C: 1 -> 10' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B2_Two_Of_Three_Ordered_Members_Should_Be_Able_To_Move_Past_A_Frozen_Third()
    {
        ISpecification<Item> rule = Spec.Where<Item>(i => i.Start < i.Review && i.Review < i.End);
        Item item = new() { Start = new DateTime(2026, 5, 1), Review = new DateTime(2026, 2, 1), End = new DateTime(2026, 1, 1) };

        // The start is fixed: the review and the end have to move after it.
        CounterfactualResult result = rule.HowToSatisfy(item, o => o.Freeze(i => i.Start));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'Review -> 2026-05-02, End -> 2026-05-03' works, but the result is {Outcome(result)}");
    }

    // ---- C: the values considered for a parent are not carried to the peers of its children ----

    [Fact]
    public void C1_A_Peer_Of_A_Child_Should_Be_Offered_The_Value_Under_A_Considered_Parent()
    {
        Tier silver = new() { Name = "Silver", MinSpend = 100m };
        Tier gold = new() { Name = "Gold", MinSpend = 1000m };
        ISpecification<Customer> upgraded = Spec.Where<Customer>(c => c.Tier != silver && c.Tier.MinSpend <= c.Spend);

        upgraded.IsSatisfiedBy(new Customer { Tier = gold, Spend = 1000m }).ShouldBeTrue();

        CounterfactualResult result = upgraded.HowToSatisfy(
            new Customer { Tier = silver, Spend = 150m },
            o => o.Consider(c => c.Tier, gold).Freeze(c => c.Tier.MinSpend));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'Tier: Silver -> Gold, Spend: 150 -> 1000' works, but the result is {Outcome(result)}");
    }

    // ---- D: every alternative should hold once applied ----

    [Fact]
    public void D1_Every_Alternative_Should_Hold_When_Applied_To_A_Copy()
    {
        Tier silver = new() { Name = "Silver", MinSpend = 100m, MaxSpend = 500m };
        Tier gold = new() { Name = "Gold", MinSpend = 1000m, MaxSpend = 5000m };

        (string Name, ISpecification<Customer> Rule)[] rules =
        [
            ("range", Spec.Where<Customer>(c => c.Tier == gold && c.Tier.MinSpend <= c.Spend && c.Spend <= c.Tier.MaxSpend && c.Spend <= c.Budget)),
            ("fallback", Spec.Where<Customer>(c => c.Fallback == gold && c.Fallback!.MinSpend <= c.Spend && c.Tier.MinSpend < c.Fallback.MinSpend)),
            ("either", Spec.Where<Customer>(c => (c.Tier == gold || c.Tier.MaxSpend >= 2000m) && c.Spend > c.Tier.MinSpend && c.Budget >= c.Spend)),
        ];

        foreach ((string name, ISpecification<Customer> rule) in rules)
        {
            Customer Make() => new() { Tier = new Tier { Name = "Silver", MinSpend = 100m, MaxSpend = 500m }, Spend = 50m, Budget = 20m };

            CounterfactualResult result = rule.HowToSatisfy(Make(), o => o.MaxChanges = 4);
            if (name != "range")
                result.Alternatives.ShouldNotBeEmpty($"{name}: {Outcome(result)}");

            foreach (Counterfactual alternative in result.Alternatives)
            {
                gold.MinSpend = 1000m;
                gold.MaxSpend = 5000m;
                Customer copy = Make();
                Apply(copy, alternative);

                rule.IsSatisfiedBy(copy).ShouldBeTrue($"{name}: alternative '{alternative}' does not hold once applied");
                gold.MinSpend.ShouldBe(1000m, $"{name}: alternative '{alternative}' rewrote the shared tier");
                gold.MaxSpend.ShouldBe(5000m, $"{name}: alternative '{alternative}' rewrote the shared tier");
                alternative.Changes.Any(a => alternative.Changes.Any(b => a.Member.StartsWith(b.Member + ".", StringComparison.Ordinal)))
                    .ShouldBeFalse($"{name}: alternative '{alternative}' changes a member with its parent");
            }
        }
    }

    [Fact]
    public void D2_Char_Peers_Should_Move_Together()
    {
        ISpecification<Item> rule = Spec.Where<Item>(i => i.Grade >= i.MinGrade && i.MinGrade >= 'C');

        CounterfactualResult result = rule.HowToSatisfy(new Item { Grade = 'A', MinGrade = 'B' });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(Outcome(result));
        foreach (Counterfactual alternative in result.Alternatives)
        {
            Item copy = new() { Grade = 'A', MinGrade = 'B' };
            Apply(copy, alternative);
            rule.IsSatisfiedBy(copy).ShouldBeTrue(alternative.ToString());
        }
    }

    [Fact]
    public void B3_A_Peer_Of_A_Peer_Of_A_Child_Should_Follow_A_Replaced_Parent()
    {
        Tier gold = new() { Name = "Gold", MinSpend = 1000m, MaxSpend = 5000m };
        ISpecification<Customer> rule = Spec.Where<Customer>(c => c.Tier == gold && c.Tier.MinSpend <= c.Spend && c.Spend <= c.Budget);

        Customer customer = new() { Tier = new Tier { Name = "Silver", MinSpend = 100m, MaxSpend = 500m }, Spend = 50m, Budget = 20m };
        rule.IsSatisfiedBy(new Customer { Tier = gold, Spend = 1000m, Budget = 1000m }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(customer);

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'Tier -> Gold, Spend -> 1000, Budget -> 1000' works, but the result is {Outcome(result)}");
    }

    private sealed class Wide
    {
        public Int128 Big { get; set; }
        public nint Native { get; set; }
        public Half Small { get; set; }
    }

    [Fact]
    public void F1_Wide_Numeric_Types_Should_Be_Stepped_Past_A_Strict_Bound()
    {
        Int128 five = 5;
        CounterfactualResult big = Spec.Where<Wide>(w => w.Big > five).HowToSatisfy(new Wide());

        (big.IsAchievable || !big.IsExhaustive).ShouldBeTrue($"Int128: {Outcome(big)}");
    }

    // ---- E: time ----

    [Fact]
    public void E1_Six_Ordered_Bounded_Members_Should_Finish_Quickly()
    {
        ISpecification<Item> rule = Spec.Where<Item>(i =>
            i.A >= 10 && i.A <= 20 && i.B >= 30 && i.B <= 40 && i.C >= 50 && i.C <= 60
            && i.D >= 70 && i.D <= 80 && i.E >= 90 && i.E <= 100 && i.F >= 110 && i.F <= 120
            && i.A < i.B && i.B < i.C && i.C < i.D && i.D < i.E && i.E < i.F
            && i.A != i.C && i.B != i.D && i.C != i.E && i.D != i.F && i.A != i.F && i.B != i.E);

        Stopwatch watch = Stopwatch.StartNew();
        CounterfactualResult result = rule.HowToSatisfy(new Item(), o => o.MaxChanges = 6);
        watch.Stop();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20), $"took {watch.Elapsed}, {Outcome(result)}");
        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"took {watch.Elapsed}, {Outcome(result)}");
    }
}
