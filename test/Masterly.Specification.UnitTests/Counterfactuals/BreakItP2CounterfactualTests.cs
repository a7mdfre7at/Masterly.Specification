using System.Diagnostics;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 2, area what-if-fixes: proofs for the counterfactual engine.
public class BreakItP2CounterfactualTests
{
    private sealed class Tier
    {
        public string Name { get; set; } = "";
        public decimal MinSpend { get; set; }

        public override string ToString() => Name;
    }

    private sealed class Address
    {
        public string City { get; set; } = "";
    }

    private sealed class Customer
    {
        public Tier Tier { get; set; } = new();
        public decimal Spend { get; set; }
        public Address? Address { get; set; }
        public string Country { get; set; } = "";
        public List<string> Allowed { get; set; } = [];
    }

    private sealed class Item
    {
        public char Grade { get; set; }
        public float Weight { get; set; }
        public float Tolerance { get; set; }
        public double Ratio { get; set; }
        public DateTime ExpiresAt { get; set; }
        public int A { get; set; }
        public int B { get; set; }
        public int C { get; set; }
        public int D { get; set; }
        public int E { get; set; }
        public int F { get; set; }
        public string? Name { get; set; }
    }

    private static string Outcome(CounterfactualResult result) => $"'{result}' with IsExhaustive = {result.IsExhaustive}";

    // Applies an alternative to the object the way a caller acting on it would: in the order given.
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

    // ---- A: a peer's value is read from the object before the parent is replaced ----

    [Fact]
    public void A1_A_Member_Compared_With_A_Child_Of_A_Replaced_Parent_Should_Be_Offered_The_New_Value()
    {
        Tier silver = new() { Name = "Silver", MinSpend = 100m };
        Tier gold = new() { Name = "Gold", MinSpend = 1000m };
        ISpecification<Customer> goldInGoodStanding = Spec.Where<Customer>(c => c.Tier == gold && c.Tier.MinSpend <= c.Spend);

        // Moving to Gold and spending 1000 is all it takes.
        goldInGoodStanding.IsSatisfiedBy(new Customer { Tier = gold, Spend = 1000m }).ShouldBeTrue();

        // A tier's threshold is not the customer's to change.
        CounterfactualResult result = goldInGoodStanding.HowToSatisfy(
            new Customer { Tier = silver, Spend = 150m },
            o => o.Freeze(c => c.Tier.MinSpend));

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"'Tier: Silver -> Gold, Spend: 150 -> 1000' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void A2_Without_A_Freeze_The_Only_Alternative_Rewrites_The_Shared_Tier()
    {
        Tier silver = new() { Name = "Silver", MinSpend = 100m };
        Tier gold = new() { Name = "Gold", MinSpend = 1000m };
        ISpecification<Customer> goldInGoodStanding = Spec.Where<Customer>(c => c.Tier == gold && c.Tier.MinSpend <= c.Spend);

        CounterfactualResult result = goldInGoodStanding.HowToSatisfy(new Customer { Tier = silver, Spend = 150m });

        result.IsExhaustive.ShouldBeTrue();
        result.Alternatives.Select(a => string.Join("+", a.Changes.Select(c => c.Member))).ShouldContain("Tier+Spend", Outcome(result));
    }

    [Fact]
    public void A3_An_Alternative_That_Changes_A_Parent_And_Its_Child_Should_Work_When_Applied_As_Listed()
    {
        Tier gold = new() { Name = "Gold", MinSpend = 1000m };
        ISpecification<Customer> goldInGoodStanding = Spec.Where<Customer>(c => c.Tier.MinSpend <= c.Spend && c.Tier == gold);

        CounterfactualResult result = goldInGoodStanding.HowToSatisfy(
            new Customer { Tier = new Tier { Name = "Silver", MinSpend = 100m }, Spend = 150m });

        result.Alternatives.ShouldNotBeEmpty();

        foreach (Counterfactual alternative in result.Alternatives)
        {
            gold.MinSpend = 1000m;
            Customer copy = new() { Tier = new Tier { Name = "Silver", MinSpend = 100m }, Spend = 150m };

            Apply(copy, alternative);

            goldInGoodStanding.IsSatisfiedBy(copy).ShouldBeTrue($"alternative '{alternative}' does not satisfy the specification once applied");
            gold.MinSpend.ShouldBe(1000m, $"alternative '{alternative}' rewrote the shared Gold tier");
        }
    }

    [Fact]
    public void A4_Two_Members_Compared_With_Each_Other_Should_Be_Able_To_Move_Together()
    {
        // A range that must start at 10 or later: 10 <= B < A.
        ISpecification<Item> rule = Spec.Where<Item>(i => i.A > i.B && i.B >= 10);
        rule.IsSatisfiedBy(new Item { A = 11, B = 10 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Item { A = 5, B = 3 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'A: 5 -> 11, B: 3 -> 10' works, but the result is {Outcome(result)}");
    }

    // ---- B: values next to a constant are missing for char, float and some doubles ----

    [Fact]
    public void B1_A_Char_Member_Should_Be_Offered_A_Value_Past_The_Constant()
    {
        ISpecification<Item> aboveB = Spec.Where<Item>(i => i.Grade > 'B');
        aboveB.IsSatisfiedBy(new Item { Grade = 'C' }).ShouldBeTrue();

        CounterfactualResult result = aboveB.HowToSatisfy(new Item { Grade = 'A' });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"Grade: A -> C works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B2_A_Char_Member_Should_Be_Offered_A_Value_That_Violates_An_Inclusive_Bound()
    {
        ISpecification<Item> atLeastB = Spec.Where<Item>(i => i.Grade >= 'B');

        CounterfactualResult result = atLeastB.HowToViolate(new Item { Grade = 'C' });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"Grade: C -> A works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B3_A_Float_Member_Should_Be_Offered_A_Value_Past_A_Large_Constant()
    {
        ISpecification<Item> heavy = Spec.Where<Item>(i => i.Weight > 20000000f);
        heavy.IsSatisfiedBy(new Item { Weight = 20000002f }).ShouldBeTrue();

        CounterfactualResult result = heavy.HowToSatisfy(new Item { Weight = 5f });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"a heavier weight works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B4_A_Float_Member_Should_Be_Offered_A_Value_Past_A_Small_Constant()
    {
        ISpecification<Item> tight = Spec.Where<Item>(i => i.Tolerance < 0.00001f);
        tight.IsSatisfiedBy(new Item { Tolerance = 0.000009f }).ShouldBeTrue();

        CounterfactualResult result = tight.HowToSatisfy(new Item { Tolerance = 0.5f });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"a smaller tolerance works, but the result is {Outcome(result)}");
    }

    [Theory]
    [InlineData(100.0, 3.0)]
    [InlineData(10.1, 1.0 / 3)]
    [InlineData(200.0, 7.0)]
    [InlineData(1000.0, 7.0)]
    [InlineData(50.0, 3.0)]
    public void B5_A_Computed_Double_Threshold_Should_Have_A_Value_Just_Past_It(double numerator, double denominator)
    {
        double threshold = numerator / denominator;
        ISpecification<Item> above = Spec.Where<Item>(i => i.Ratio > threshold);
        above.IsSatisfiedBy(new Item { Ratio = threshold + 1 }).ShouldBeTrue();

        CounterfactualResult result = above.HowToSatisfy(new Item { Ratio = 0.1 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"threshold {threshold:R}: a larger ratio works, but the result is {Outcome(result)}");
    }

    // ---- C: a child of a null parent ----

    // ---- D: a member compared with a collection held by the object ----

    private sealed class Applicant
    {
        public int? Age { get; set; }
    }

    // ---- E: controls that should hold ----

    [Fact]
    public void E1_The_Callers_Object_Should_Not_Be_Changed()
    {
        Tier silver = new() { Name = "Silver", MinSpend = 100m };
        Tier gold = new() { Name = "Gold", MinSpend = 1000m };
        ISpecification<Customer> rule = Spec.Where<Customer>(c => c.Tier == gold && c.Tier.MinSpend <= c.Spend && c.Address!.City == "Paris");
        Customer customer = new() { Tier = silver, Spend = 150m, Address = new Address { City = "Rome" } };

        rule.HowToSatisfy(customer, o => o.MaxChanges = 6);
        rule.HowToViolate(customer);

        customer.Tier.ShouldBeSameAs(silver);
        customer.Spend.ShouldBe(150m);
        customer.Address!.City.ShouldBe("Rome");
        silver.MinSpend.ShouldBe(100m);
        gold.MinSpend.ShouldBe(1000m);
    }

    [Fact]
    public void E2_A_Shifted_Clock_Should_Be_Pinned_Once_For_The_Search()
    {
        ISpecification<Item> valid = Temporal<Item>.For(i => i.ExpiresAt).InTheFuture().Shifted(TimeSpan.FromDays(30));
        Item item = new() { ExpiresAt = DateTime.UtcNow.AddDays(10) };

        CounterfactualResult result = valid.HowToSatisfy(item);

        result.IsAchievable.ShouldBeTrue(Outcome(result));
        DateTime to = (DateTime)result.Best!.Changes[0].To!;
        (to - DateTime.UtcNow).ShouldBeInRange(TimeSpan.FromDays(29.9), TimeSpan.FromDays(30.1));

        // A pin stays where it was put.
        ISpecification<Item> pinned = Temporal<Item>.For(i => i.ExpiresAt).InTheFuture().AsOf(new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
        DateTime pinnedTo = (DateTime)pinned.HowToSatisfy(item).Best!.Changes[0].To!;
        pinnedTo.ShouldBeInRange(new DateTime(2030, 1, 1).AddTicks(1), new DateTime(2030, 1, 2));
    }

    [Fact]
    public void E3_A_Search_That_Throws_On_Every_Candidate_Should_Finish()
    {
        int[] wanted = [.. Enumerable.Range(1, 16).Select(i => i * 100)];
        ISpecification<Item> rule = Spec.Where<Item>(i =>
            wanted.Contains(i.A) && wanted.Contains(i.B) && wanted.Contains(i.C) && wanted.Contains(i.D) && wanted.Contains(i.E) && wanted.Contains(i.F)
            && i.Name!.Length > 3);

        Stopwatch watch = Stopwatch.StartNew();
        CounterfactualResult result = rule.HowToSatisfy(new Item(), o => o.MaxChanges = 6);
        watch.Stop();

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30), $"took {watch.Elapsed}, {Outcome(result)}");
    }
}
