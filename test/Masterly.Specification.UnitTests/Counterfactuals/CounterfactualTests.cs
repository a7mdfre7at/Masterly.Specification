using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class CounterfactualTests
{
    private enum Tier
    {
        Bronze,
        Silver,
        Gold
    }

    private sealed class Address
    {
        public string City { get; init; } = "";
    }

    private sealed class Applicant
    {
        public string Name { get; init; } = "";
        public int Age { get; init; }
        public decimal Income { get; init; }
        public string Country { get; init; } = "US";
        public bool HasCoSigner { get; init; }
        public int? CreditScore { get; init; }
        public double Ratio { get; init; }
        public string? Email { get; init; }
        public Tier Tier { get; init; }
        public decimal Spent { get; init; }
        public decimal Budget { get; init; }
        public Address Address { get; init; } = new();
        public DateTime JoinedAt { get; init; } = new(2020, 1, 1);

        public override string ToString() => Name;
    }

    private sealed class EligibleForLoan : Specification<Applicant>
    {
        public override Expression<Func<Applicant, bool>> ToExpression() =>
            a => a.Age >= 18 && (a.Income >= 50000m || a.HasCoSigner) && (a.Country == "US" || a.Country == "CA");
    }

    private static string[] Describe(CounterfactualResult result) =>
        [.. result.Alternatives.Select(static a => a.ToString())];

    [Fact]
    public void HowToSatisfy_Should_Find_Every_Minimal_Set_Of_Changes()
    {
        Applicant teen = new() { Age = 16, Income = 42000m };

        CounterfactualResult result = new EligibleForLoan().HowToSatisfy(teen);

        result.IsAlreadyAchieved.ShouldBeFalse();
        result.IsAchievable.ShouldBeTrue();
        result.IsExhaustive.ShouldBeTrue();
        Describe(result).ShouldBe(["Age: 16 -> 18, Income: 42000 -> 50000", "Age: 16 -> 18, HasCoSigner: false -> true"]);
        result.Best!.Satisfies.ShouldContain("Age >= 18");
        result.Best.Satisfies.ShouldContain("Income >= 50000");
        result.Best.Breaks.ShouldBeEmpty();
    }

    [Fact]
    public void HowToSatisfy_Should_Report_No_Change_For_An_Object_That_Already_Qualifies()
    {
        CounterfactualResult result = new EligibleForLoan().HowToSatisfy(new Applicant { Age = 30, Income = 90000m });

        result.IsAlreadyAchieved.ShouldBeTrue();
        result.Alternatives.ShouldBeEmpty();
        result.ToString().ShouldBe("No change needed.");
    }

    [Fact]
    public void A_Frozen_Member_Should_Never_Be_Changed()
    {
        Applicant teen = new() { Age = 16, Income = 42000m };

        CounterfactualResult result = new EligibleForLoan().HowToSatisfy(teen, o => o.Freeze(a => a.Age));

        result.IsAchievable.ShouldBeFalse();
        result.ToString().ShouldStartWith("No change to at most 3 member(s)");

        CounterfactualResult income = new EligibleForLoan().HowToSatisfy(new Applicant { Age = 30, Income = 1000m }, o => o.Freeze(a => a.Income));
        Describe(income).ShouldBe(["HasCoSigner: false -> true"]);
    }

    [Fact]
    public void Monotonic_Members_Should_Only_Move_In_Their_Direction()
    {
        ISpecification<Applicant> workingAge = Spec.Where<Applicant>(a => a.Age >= 18 && a.Age <= 65);
        Applicant retiree = new() { Age = 70 };

        Describe(workingAge.HowToSatisfy(retiree)).ShouldBe(["Age: 70 -> 65"]);
        workingAge.HowToSatisfy(retiree, o => o.OnlyIncrease(a => a.Age)).IsAchievable.ShouldBeFalse();

        ISpecification<Applicant> affordable = Spec.Where<Applicant>(a => a.Spent <= 100m);
        Describe(affordable.HowToSatisfy(new Applicant { Spent = 120m }, o => o.OnlyDecrease(a => a.Spent))).ShouldBe(["Spent: 120 -> 100"]);
    }

    [Fact]
    public void Strict_Comparisons_Should_Step_At_The_Precision_Of_The_Constant()
    {
        Describe(Spec.Where<Applicant>(a => a.Income > 50000m).HowToSatisfy(new Applicant { Income = 100m }))
            .ShouldBe(["Income: 100 -> 50001"]);
        Describe(Spec.Where<Applicant>(a => a.Income > 50000.50m).HowToSatisfy(new Applicant { Income = 100m }))
            .ShouldBe(["Income: 100 -> 50000.51"]);
        Describe(Spec.Where<Applicant>(a => a.Ratio > 0.5).HowToSatisfy(new Applicant { Ratio = 0.1 }))
            .ShouldBe(["Ratio: 0.1 -> 0.6"]);
        Describe(Spec.Where<Applicant>(a => a.Age < 18).HowToSatisfy(new Applicant { Age = 40 }))
            .ShouldBe(["Age: 40 -> 17"]);
        Describe(Spec.Where<Applicant>(a => a.JoinedAt < new DateTime(2019, 6, 1)).HowToSatisfy(new Applicant()))
            .ShouldBe(["JoinedAt: 2020-01-01 -> 2019-05-31"]);
    }

    [Fact]
    public void Values_Should_Come_From_Collections_Strings_Enums_And_Nulls()
    {
        string[] allowed = ["US", "CA"];

        Describe(Spec.Where<Applicant>(a => allowed.Contains(a.Country)).HowToSatisfy(new Applicant { Country = "FR" }))
            .ShouldBe(["Country: \"FR\" -> \"US\""]);
        Describe(Spec.Where<Applicant>(a => a.Name.StartsWith("A")).HowToSatisfy(new Applicant { Name = "Bob" }))
            .ShouldBe(["Name: \"Bob\" -> \"A\""]);
        Describe(Spec.Where<Applicant>(a => a.CreditScore >= 700).HowToSatisfy(new Applicant()))
            .ShouldBe(["CreditScore: null -> 700"]);

        CounterfactualResult notGold = Spec.Where<Applicant>(a => a.Tier != Tier.Gold).HowToSatisfy(new Applicant { Tier = Tier.Gold });
        notGold.Best!.Changes.Single().To.ShouldBe(Tier.Bronze);

        CounterfactualResult email = Spec.Where<Applicant>(a => a.Email != null).HowToSatisfy(new Applicant());
        MemberChange change = email.Best!.Changes.Single();
        change.To.ShouldBe("");
        change.IsExample.ShouldBeTrue();
        change.ToString().ShouldBe("Email: null -> \"\" (for example)");
    }

    [Fact]
    public void Members_Compared_With_Each_Other_Should_Each_Be_Able_To_Move()
    {
        ISpecification<Applicant> withinBudget = Spec.Where<Applicant>(a => a.Spent <= a.Budget);

        Describe(withinBudget.HowToSatisfy(new Applicant { Spent = 120m, Budget = 100m }))
            .ShouldBe(["Spent: 120 -> 100", "Budget: 100 -> 120"]);
    }

    [Fact]
    public void Nested_Members_And_Composed_Specifications_Should_Be_Supported()
    {
        ISpecification<Applicant> parisian = Spec.Where<Applicant>(a => a.Address.City == "Paris");
        ISpecification<Applicant> adult = Property<Applicant>.For(a => a.Age).GreaterThanOrEqual(18).Named("Adult");

        CounterfactualResult result = parisian.And(adult).HowToSatisfy(new Applicant { Age = 17, Address = new Address { City = "Lyon" } });

        // Changes are listed in the order the members appear in the specification.
        Describe(result).ShouldBe(["Address.City: \"Lyon\" -> \"Paris\", Age: 17 -> 18"]);
        result.Best!.Satisfies.ShouldContain(s => s.StartsWith("Adult"));
    }

    [Fact]
    public void Breaks_Should_List_The_Conditions_A_Change_Gives_Up()
    {
        ISpecification<Applicant> exactlyOne = Specifications.Exactly(1,
            Spec.Where<Applicant>(a => a.Age >= 18),
            Spec.Where<Applicant>(a => a.Income >= 50000m));

        CounterfactualResult result = exactlyOne.HowToSatisfy(new Applicant { Age = 30, Income = 60000m });

        result.Alternatives.Count.ShouldBe(2);
        result.Alternatives.ShouldAllBe(a => a.Changes.Count == 1 && a.Breaks.Count == 1 && a.Satisfies.Count == 0);
        result.Alternatives.Select(a => a.Breaks[0]).ShouldBe(["Age >= 18", "Income >= 50000"], ignoreOrder: true);
    }

    [Fact]
    public void HowToViolate_Should_Show_How_Fragile_An_Outcome_Is()
    {
        Applicant applicant = new() { Age = 30, Income = 50000m, Country = "CA" };

        CounterfactualResult result = new EligibleForLoan().HowToViolate(applicant);

        // Every single change that loses the loan; the co-signer flag cannot, and "US" is also allowed.
        Describe(result).ShouldBe(["Age: 30 -> 17", "Income: 50000 -> 49999", "Country: \"CA\" -> \"\" (for example)"], ignoreOrder: true);
    }

    [Fact]
    public void NearMisses_Should_Find_The_Items_One_Change_Away()
    {
        Applicant[] applicants =
        [
            new() { Name = "Ann", Age = 30, Income = 90000m },
            new() { Name = "Ben", Age = 17, Income = 90000m },
            new() { Name = "Cid", Age = 16, Income = 1000m },
            new() { Name = "Dee", Age = 40, Income = 49000m, Country = "FR" },
            new() { Name = "Eve", Age = 40, Income = 49000m },
        ];

        List<NearMiss<Applicant>> nearMisses = applicants.NearMisses(new EligibleForLoan()).ToList();

        nearMisses.Select(n => n.Item.Name).ShouldBe(["Ben", "Eve"]);
        nearMisses[0].ToString().ShouldBe("Ben: Age: 17 -> 18");
        nearMisses[1].Best.ToString().ShouldBe("Income: 49000 -> 50000");
        nearMisses[1].Result.Alternatives.Select(a => a.ToString()).ShouldContain("HasCoSigner: false -> true");

        applicants.NearMisses(new EligibleForLoan(), o => o.MaxChanges = 2).Select(n => n.Item.Name).ShouldBe(["Ben", "Cid", "Dee", "Eve"]);
    }

    [Fact]
    public void HowToComply_Should_Target_The_Error_Rules_Of_A_Policy()
    {
        Policy<Applicant> policy = Policy.For<Applicant>()
            .Require(a => a.Age >= 18, "Must be an adult.")
            .Warn(a => a.Income >= 100000m, "Low income.");

        Describe(policy.HowToComply(new Applicant { Age = 15, Income = 0m })).ShouldBe(["Age: 15 -> 18"]);
    }

    [Fact]
    public void Considered_Values_Should_Be_Tried_As_Well()
    {
        ISpecification<Applicant> longName = Spec.Where<Applicant>(a => a.Name.Length >= 5);

        longName.HowToSatisfy(new Applicant { Name = "Al" }).IsAchievable.ShouldBeFalse();
        Describe(longName.HowToSatisfy(new Applicant { Name = "Al" }, o => o.Consider(a => a.Name, "Alfred", "Alan")))
            .ShouldBe(["Name: \"Al\" -> \"Alfred\""]);
    }

    [Fact]
    public void Options_And_Arguments_Should_Be_Validated()
    {
        ISpecification<Applicant> adult = Spec.Where<Applicant>(a => a.Age >= 18);

        Should.Throw<ArgumentOutOfRangeException>(() => adult.HowToSatisfy(new Applicant(), o => o.MaxChanges = 0));
        Should.Throw<ArgumentOutOfRangeException>(() => adult.HowToSatisfy(new Applicant(), o => o.MaxChanges = 7));
        Should.Throw<ArgumentException>(() => adult.HowToSatisfy(new Applicant(), o => o.Freeze(a => a.Name.Length)));
        Should.Throw<ArgumentException>(() => adult.HowToSatisfy(new Applicant(), o => o.Freeze(a => 5)));
        Should.Throw<ArgumentNullException>(() => ((ISpecification<Applicant>)null!).HowToSatisfy(new Applicant()));
        Should.Throw<ArgumentNullException>(() => ((IEnumerable<Applicant>)null!).NearMisses(adult));
        Should.Throw<ArgumentNullException>(() => Array.Empty<Applicant>().NearMisses(null!));
    }

    [Fact]
    public void Every_Alternative_Should_Hold_When_Applied_To_A_Real_Copy_And_Be_Minimal()
    {
        var random = new Random(20261117);
        string[] countries = ["US", "CA", "FR", "SY"];
        ISpecification<Applicant>[] specifications =
        [
            new EligibleForLoan(),
            Spec.Where<Applicant>(a => a.Spent <= a.Budget || a.Tier == Tier.Gold),
            Specifications.AtLeast(2,
                Spec.Where<Applicant>(a => a.CreditScore >= 650),
                Spec.Where<Applicant>(a => a.Ratio < 0.4),
                Spec.Where<Applicant>(a => a.Income > 30000m),
                Spec.Where<Applicant>(a => countries.Take(2).Contains(a.Country))),
            Spec.Where<Applicant>(a => a.Age >= 21).Xor(Spec.Where<Applicant>(a => a.HasCoSigner && a.Tier != Tier.Bronze)),
        ];

        int checkedAlternatives = 0;

        for (int i = 0; i < 300; i++)
        {
            Applicant applicant = new()
            {
                Age = random.Next(10, 80),
                Income = random.Next(0, 100) * 1000m,
                Country = countries[random.Next(countries.Length)],
                HasCoSigner = random.Next(2) == 0,
                CreditScore = random.Next(3) == 0 ? null : random.Next(300, 850),
                Ratio = Math.Round(random.NextDouble(), 2),
                Tier = (Tier)random.Next(3),
                Spent = random.Next(0, 200),
                Budget = random.Next(0, 200),
            };

            foreach (ISpecification<Applicant> specification in specifications)
            {
                CounterfactualResult result = specification.HowToSatisfy(applicant);
                result.IsAlreadyAchieved.ShouldBe(specification.IsSatisfiedBy(applicant));

                foreach (Counterfactual alternative in result.Alternatives)
                {
                    Applicant copy = Apply(applicant, alternative);
                    specification.IsSatisfiedBy(copy).ShouldBeTrue($"{alternative} on {specification.Describe()}");
                    checkedAlternatives++;

                    HashSet<string> members = [.. alternative.Changes.Select(c => c.Member)];
                    result.Alternatives.ShouldNotContain(other => other != alternative
                        && other.Changes.All(c => members.Contains(c.Member)));
                }

                specification.HowToViolate(applicant).Alternatives.ShouldAllBe(a => !specification.IsSatisfiedBy(Apply(applicant, a)));
            }
        }

        checkedAlternatives.ShouldBeGreaterThan(500);
    }

    private static Applicant Apply(Applicant applicant, Counterfactual alternative)
    {
        Applicant copy = (Applicant)typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(applicant, null)!;

        foreach (MemberChange change in alternative.Changes)
            typeof(Applicant).GetProperty(change.Member)!.SetValue(copy, change.To);

        return copy;
    }

    [Fact]
    public void An_Unsatisfiable_Specification_Should_Have_No_Alternatives()
    {
        ISpecification<Applicant> impossible = Spec.Where<Applicant>(a => a.Age > 10 && a.Age < 5);

        CounterfactualResult result = impossible.HowToSatisfy(new Applicant { Age = 7 });

        result.IsAchievable.ShouldBeFalse();
        result.IsExhaustive.ShouldBeTrue();
    }
}
