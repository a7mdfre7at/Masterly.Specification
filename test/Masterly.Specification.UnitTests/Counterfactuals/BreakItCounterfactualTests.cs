using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 1, area what-if-engines: proofs for the counterfactual engine.
public class BreakItCounterfactualTests
{
    private sealed record Tier(string Name, decimal MinSpend)
    {
        public static readonly Tier Silver = new("Silver", 100m);
        public static readonly Tier Gold = new("Gold", 1000m);
        public static readonly Tier Promo = new("Promo", 0m);

        public override string ToString() => Name;
    }

    private sealed class Customer
    {
        public Tier Tier { get; set; } = Tier.Silver;
        public decimal Spend { get; set; }
    }

    private sealed class Token
    {
        public DateTime ExpiresAt { get; set; }
    }

    private sealed class Item
    {
        public int Code { get; set; }
        public char Grade { get; set; }
    }

    // Applies an alternative to the object the way a caller acting on it would.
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

    // Finding: an override of a parent path (Tier) does not reach reads of its children (Tier.MinSpend).
    [Fact]
    public void Every_Alternative_Should_Achieve_The_Outcome_When_Applied()
    {
        ISpecification<Customer> goldInGoodStanding =
            Spec.Where<Customer>(c => c.Tier == Tier.Gold && c.Tier.MinSpend <= c.Spend);

        CounterfactualResult result = goldInGoodStanding.HowToSatisfy(new Customer { Tier = Tier.Silver, Spend = 150m });

        result.Alternatives.ShouldNotBeEmpty();

        foreach (Counterfactual alternative in result.Alternatives)
        {
            Customer copy = new() { Tier = Tier.Silver, Spend = 150m };

            // Only alternatives that can be applied by setting properties (no change to a shared tier's own members).
            if (alternative.Changes.Any(c => c.Member.StartsWith("Tier.", StringComparison.Ordinal)))
                continue;

            Apply(copy, alternative);
            goldInGoodStanding.IsSatisfiedBy(copy).ShouldBeTrue($"alternative '{alternative}' does not satisfy the specification once applied");
        }
    }

    // Same root cause, other direction: the single change that really works is not found, yet IsExhaustive is true.
    [Fact]
    public void A_Single_Change_That_Works_Should_Be_Found_When_The_Search_Is_Exhaustive()
    {
        ISpecification<Customer> promoInGoodStanding =
            Spec.Where<Customer>(c => c.Tier == Tier.Promo && c.Tier.MinSpend <= c.Spend);

        Customer moved = new() { Tier = Tier.Promo, Spend = 50m };
        promoInGoodStanding.IsSatisfiedBy(moved).ShouldBeTrue("changing Tier alone really is enough");

        CounterfactualResult result = promoInGoodStanding.HowToSatisfy(new Customer { Tier = Tier.Silver, Spend = 50m });

        result.IsExhaustive.ShouldBeTrue();
        result.Alternatives.Select(a => a.ToString()).ShouldContain("Tier: Silver -> Promo", $"got: {result}");
    }

    // Finding: candidates come from a snapshot of the clock, the check reads the live clock.
    [Fact]
    public void InTheFuture_On_The_System_Clock_Should_Be_Achievable()
    {
        ISpecification<Token> valid = Temporal<Token>.For(t => t.ExpiresAt).InTheFuture();
        Token expired = new() { ExpiresAt = DateTime.UtcNow.AddDays(-1) };

        CounterfactualResult result = valid.HowToSatisfy(expired);

        result.IsExhaustive.ShouldBeTrue();
        result.IsAchievable.ShouldBeTrue($"got: {result}");
    }

    [Fact]
    public void A_Hand_Written_UtcNow_Comparison_Should_Be_Achievable()
    {
        ISpecification<Token> valid = Spec.Where<Token>(t => t.ExpiresAt > DateTime.UtcNow);
        Token expired = new() { ExpiresAt = DateTime.UtcNow.AddDays(-1) };

        CounterfactualResult result = valid.HowToSatisfy(expired);

        result.IsExhaustive.ShouldBeTrue();
        result.IsAchievable.ShouldBeTrue($"got: {result}");
    }

    // Finding: candidates beyond the 48 nearest are dropped silently and the result still claims to be exhaustive.
    [Fact]
    public void A_Truncated_Candidate_List_Should_Not_Claim_To_Be_Exhaustive()
    {
        int[] blocked = [.. Enumerable.Range(1, 30).Select(i => i * 5)];
        ISpecification<Item> allowed = Spec.Where<Item>(i => !blocked.Contains(i.Code) && i.Code >= 1000);

        allowed.IsSatisfiedBy(new Item { Code = 1000 }).ShouldBeTrue();

        CounterfactualResult result = allowed.HowToSatisfy(new Item { Code = 5 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue(
            $"Code: 5 -> 1000 works, but the result is '{result}' with IsExhaustive = {result.IsExhaustive}");
    }

    [Fact]
    public void A_Char_Member_Should_Be_Offered_The_Constant_It_Is_Compared_With()
    {
        ISpecification<Item> topGrade = Spec.Where<Item>(i => i.Grade == 'A');

        CounterfactualResult result = topGrade.HowToSatisfy(new Item { Grade = 'B' });

        result.IsAchievable.ShouldBeTrue($"got: '{result}' with IsExhaustive = {result.IsExhaustive}");
    }

    private interface ISoftDeletable
    {
        bool IsDeleted { get; }
    }

    private class Person
    {
        public int Age { get; set; }
        public double Ratio { get; set; }
    }

    private sealed class Employee : Person, ISoftDeletable
    {
        public bool IsDeleted { get; set; }
    }

    private sealed class NotDeleted<T> : Specification<T>
        where T : ISoftDeletable
    {
        public override System.Linq.Expressions.Expression<Func<T, bool>> ToExpression() => x => !x.IsDeleted;
    }

    // Finding: a member read through a conversion of the parameter is not seen as a member at all.
    [Fact]
    public void A_Narrowed_Specification_Should_Still_Offer_Its_Members()
    {
        ISpecification<Person> adult = Spec.Where<Person>(p => p.Age >= 18);
        ISpecification<Employee> adultEmployee = adult.Narrow<Person, Employee>();

        adultEmployee.IsSatisfiedBy(new Employee { Age = 18 }).ShouldBeTrue();

        CounterfactualResult result = adultEmployee.HowToSatisfy(new Employee { Age = 16 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"got: '{result}' with IsExhaustive = {result.IsExhaustive}");
    }

    [Fact]
    public void A_Generic_Specification_Over_An_Interface_Should_Still_Offer_Its_Members()
    {
        ISpecification<Employee> notDeleted = new NotDeleted<Employee>();

        CounterfactualResult result = notDeleted.HowToSatisfy(new Employee { IsDeleted = true });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"got: '{result}' with IsExhaustive = {result.IsExhaustive}");
    }

    [Fact]
    public void A_Computed_Double_Threshold_Should_Have_A_Value_Just_Past_It()
    {
        double threshold = 1.0 / 3;
        ISpecification<Person> aboveThird = Spec.Where<Person>(p => p.Ratio > threshold);

        CounterfactualResult result = aboveThird.HowToSatisfy(new Person { Ratio = 0.1 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"got: '{result}' with IsExhaustive = {result.IsExhaustive}");
    }
}
