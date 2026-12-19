using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7 fix (BI-7.5, BI-7.6, BI-7.7): the shapes next to the regression tests. Thresholds of scorecards of
/// different entity types cut a cycle where it closes; a threshold asked, through a composite or a wrapper, about
/// another object while it is built or evaluated gets the answer it gets anywhere else; and a memoized or cached
/// composite gives the same answer as the plain one whatever ran before it.
/// </summary>
public class BreakItP7FixCoverageScorecardScopeTests
{
    private sealed class Person
    {
        public int Experience { get; set; }
        public Company? Company { get; set; }
    }

    private sealed class Company
    {
        public int Revenue { get; set; }
        public Person? Owner { get; set; }
    }

    private sealed class Applicant
    {
        public string Name { get; set; } = "";
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
        public Applicant? Referrer { get; set; }
    }

    private static readonly ISpecification<Applicant> Vip = Spec.Where<Applicant>(a => a.IsVip);

    private static bool Helper(ISpecification<Company> specification, Company company)
    {
        return specification.IsSatisfiedBy(company);
    }

    private static (bool InMemory, bool ByExpression, double Score) Measure<T>(Scorecard<T> scorecard, ISpecification<T> threshold, T item)
    {
        return (threshold.IsSatisfiedBy(item), new[] { item }.AsQueryable().Any(threshold.ToExpression()), scorecard.Score(item));
    }

    // ---- BI-7.5: scorecards of two entity types ----

    // Person: 15 for experience, -5 when its company is good; good at 15.
    // Company: 10 for revenue, -5 when its owner is good; good at 10.
    // Asking the person: the company's penalty asks the person again, so it is left out; the company is good, so the
    // person loses 5 and is not good. Both paths must leave out that same criterion. Score is no threshold: there the
    // person's own penalty closes the cycle, the company loses 5 and is not good, so the person keeps 15.
    [Theory]
    [InlineData("lambda")]
    [InlineData("delegate")]
    [InlineData("helper")]
    public void Penalties_Across_Two_Entity_Types_Should_Agree_On_Both_Paths(string shape)
    {
        Scorecard<Person> people = Scorecard.For<Person>().Add(p => p.Experience >= 5, 15, "Experienced");
        ISpecification<Person> goodPerson = people.AtLeast(15);
        Scorecard<Company> companies = Scorecard.For<Company>()
            .Add(c => c.Revenue > 100, 10, "Revenue")
            .Add(c => c.Owner != null && goodPerson.IsSatisfiedBy(c.Owner), -5, "Owned by a good person");
        ISpecification<Company> goodCompany = companies.AtLeast(10);
        Func<Company, bool> isGood = goodCompany.IsSatisfiedBy;

        if (shape == "lambda")
            people.Add(p => p.Company != null && goodCompany.IsSatisfiedBy(p.Company), -5, "Owns a good company");
        else if (shape == "delegate")
            people.Add(p => p.Company != null && isGood(p.Company), -5, "Owns a good company");
        else
            people.Add(p => p.Company != null && Helper(goodCompany, p.Company), -5, "Owns a good company");

        Person owner = new() { Experience = 7 };
        owner.Company = new Company { Revenue = 500, Owner = owner };

        (bool inMemory, bool byExpression, double score) = Measure(people, goodPerson, owner);

        score.ShouldBe(15);
        inMemory.ShouldBeFalse();
        byExpression.ShouldBeFalse();
    }

    // The same two scorecards rewarding each other through On, where the cycle is in the expressions themselves.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_Entity_Types_Rewarding_Each_Other_Through_On_Should_Count_The_Good_Company(bool bonusFirst)
    {
        Scorecard<Person> people = Scorecard.For<Person>().Add(p => p.Experience >= 5, 10, "Experienced");
        ISpecification<Person> goodPerson = people.AtLeast(15);
        Scorecard<Company> companies = Scorecard.For<Company>();
        if (!bonusFirst)
            companies.Add(c => c.Revenue > 100, 10, "Revenue");
        companies.Add(goodPerson.On((Company c) => c.Owner!), 5, "Owned by a good person");
        if (bonusFirst)
            companies.Add(c => c.Revenue > 100, 10, "Revenue");
        ISpecification<Company> goodCompany = companies.AtLeast(10);
        people.Add(goodCompany.On((Person p) => p.Company!), 5, "Owns a good company");

        Person owner = new() { Experience = 7 };
        owner.Company = new Company { Revenue = 500, Owner = owner };

        (bool inMemory, bool byExpression, double score) = Measure(people, goodPerson, owner);

        score.ShouldBe(15);
        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
    }

    // ---- BI-7.6: a threshold asked about another object through a composite or a wrapper ----

    // Experienced 10 + a referral bonus 5 asking the referrer through each shape; the referrer is a qualified VIP.
    [Theory]
    [InlineData("or")]
    [InlineData("xor")]
    [InlineData("named")]
    [InlineData("memoized")]
    [InlineData("cached")]
    [InlineData("on")]
    public void A_Referral_Bonus_Asking_The_Threshold_About_The_Referrer_Through_A_Wrapper_Should_Count(string shape)
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> asked = null!;
        if (shape == "on")
            scorecard.Add(a => a.Referrer != null && asked.IsSatisfiedBy(a), 5, "Referred by a qualified VIP");
        else
            scorecard.Add(a => a.Referrer != null && asked.IsSatisfiedBy(a.Referrer), 5, "Referred by a qualified VIP");

        asked = shape switch
        {
            "or" => qualified.Or(Spec.Where<Applicant>(a => a.Name == "nobody")).And(Vip),
            "xor" => qualified.Xor(Spec.Where<Applicant>(a => a.Name == "nobody")),
            "named" => qualified.Named("Qualified"),
            "memoized" => qualified.And(Vip).Memoized(),
            "cached" => qualified.And(Vip).Cached(),
            _ => qualified.And(Vip).On((Applicant a) => a.Referrer!)
        };

        Applicant referrer = new() { Name = "referrer", Experience = 7, HasDegree = true, IsVip = true };
        Applicant referred = new() { Name = "referred", Experience = 7, Referrer = referrer };

        (bool inMemory, bool byExpression, double score) = Measure(scorecard, qualified, referred);

        score.ShouldBe(15);
        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
    }

    // Two applicants referring each other through a composite: the cycle between the objects ends, and is cut at the
    // criterion that closes it on both paths.
    [Fact]
    public void Applicants_Referring_Each_Other_Through_A_Composite_Should_End_And_Agree()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> qualifiedVip = qualified.And(Vip);
        scorecard.Add(a => a.Referrer != null && qualifiedVip.IsSatisfiedBy(a.Referrer), 5, "Referred by a qualified VIP");

        Applicant first = new() { Name = "first", Experience = 7, IsVip = true };
        Applicant second = new() { Name = "second", Experience = 7, IsVip = true, Referrer = first };
        first.Referrer = second;

        (bool inMemory, bool byExpression, double score) = Measure(scorecard, qualified, first);

        // Asking first: second's bonus asks first again and is left out, so second has 10 and is not qualified, and
        // neither is first. Score is the same: second's bonus is left out where first's own one asks again.
        inMemory.ShouldBeFalse();
        byExpression.ShouldBeFalse();
        score.ShouldBe(10);
    }

    // A composite of the threshold asked about the object being measured is still left out, and a composite compiled
    // earlier (Cached) leaves out the same criterion as the plain one: 10, not qualified.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Negated_Threshold_Asked_About_The_Same_Object_Should_Leave_The_Criterion_Out_Also_When_Cached(bool cached)
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> qualified = scorecard.AtLeast(15);
        ISpecification<Applicant> notQualified = null!;
        scorecard.Add(a => notQualified.IsSatisfiedBy(a), 5, "Newcomer bonus");
        notQualified = cached ? qualified.Not().Cached() : qualified.Not();

        Applicant applicant = new() { Experience = 7 };

        qualified.IsSatisfiedBy(applicant).ShouldBeFalse();
        new[] { applicant }.AsQueryable().Any(qualified.ToExpression()).ShouldBeFalse();
    }

    // A value-type scorecard: a composite asked about the same value is left out, about another value counted.
    [Fact]
    public void A_Composite_Of_A_Threshold_Over_Values_Should_Tell_The_Same_Value_From_Another()
    {
        Scorecard<int> scorecard = Scorecard.For<int>().Add(n => n >= 5, 10, "Large");
        ISpecification<int> qualified = scorecard.AtLeast(15);
        ISpecification<int> notQualified = qualified.Not();
        scorecard.Add(n => notQualified.IsSatisfiedBy(n), 5, "Not qualified itself");
        scorecard.Add(n => n >= 5 && notQualified.IsSatisfiedBy(n - 5), 5, "Its predecessor is not qualified");

        // 7: Large 10, its own ask left out, 2 is not qualified: 15.
        qualified.IsSatisfiedBy(7).ShouldBeTrue();
        new[] { 7 }.AsQueryable().Any(qualified.ToExpression()).ShouldBeTrue();
    }

    // A nullable value-type scorecard asked about null: the same null is the same object, so the cycle ends.
    [Fact]
    public void A_Composite_Of_A_Threshold_Over_Nullable_Values_Should_End_For_Null()
    {
        Scorecard<int?> scorecard = Scorecard.For<int?>().Add(n => n == null, 10, "Missing");
        ISpecification<int?> qualified = scorecard.AtLeast(15);
        ISpecification<int?> notQualified = qualified.Not();
        scorecard.Add(n => notQualified.IsSatisfiedBy(n), 5, "Not qualified itself");

        qualified.IsSatisfiedBy(null).ShouldBeFalse();
        new int?[] { null }.AsQueryable().Any(qualified.ToExpression()).ShouldBeFalse();
    }

    // ---- BI-7.7: memoized and cached composites asked while another threshold's expression is built ----

    private sealed record Tiers(ISpecification<Applicant> Senior, ISpecification<Applicant> Top, ISpecification<Applicant> Asked, Applicant Manager);

    // seniority: 10 for experience, and 5 for a degree while the manager is asked about; senior at 10.
    // standing: 10 for a degree, 5 for being senior; top at 15.
    private static Tiers BuildTiers(Func<ISpecification<Applicant>, ISpecification<Applicant>> wrap)
    {
        Applicant manager = new() { Name = "manager", Experience = 9, HasDegree = true, IsVip = true };
        Scorecard<Applicant> seniority = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> senior = seniority.AtLeast(10);
        Scorecard<Applicant> standing = Scorecard.For<Applicant>().Add(a => a.HasDegree, 10, "Degree").Add(senior, 5, "Senior");
        ISpecification<Applicant> top = standing.AtLeast(15);
        ISpecification<Applicant> asked = wrap(top);
        seniority.Add(Spec.Where<Applicant>(a => a.HasDegree).OnlyWhen(() => asked.IsSatisfiedBy(manager)), 5, "Degree, when the manager is top");

        return new Tiers(senior, top, asked, manager);
    }

    [Theory]
    [InlineData("not")]
    [InlineData("memoized-not")]
    [InlineData("memoized-named")]
    public void A_Wrapped_Tier_Asked_After_Another_Threshold_Was_Built_Should_Answer_As_The_Plain_Tier(string shape)
    {
        Func<ISpecification<Applicant>, ISpecification<Applicant>> wrap = shape switch
        {
            "not" => static t => t.Not(),
            "memoized-not" => static t => t.Not().Memoized(),
            _ => static t => t.Named("Top").Memoized()
        };
        bool negated = shape.EndsWith("not", StringComparison.Ordinal);

        Tiers tiers = BuildTiers(wrap);
        _ = tiers.Senior.ToExpression();
        bool asked = tiers.Asked.IsSatisfiedBy(tiers.Manager);

        asked.ShouldBe(negated ? !tiers.Top.IsSatisfiedBy(tiers.Manager) : tiers.Top.IsSatisfiedBy(tiers.Manager));
        asked.ShouldBe(!negated);
    }

    // A condition that builds an unrelated threshold's expression while another threshold is built gets the full
    // expression, which a query provider can translate, not a call to the threshold.
    [Fact]
    public void An_Unrelated_Threshold_Built_By_A_Condition_During_A_Build_Should_Be_Built_In_Full()
    {
        ISpecification<Applicant> other = Scorecard.For<Applicant>().Add(a => a.HasDegree, 10, "Degree").AtLeast(10);
        string? built = null;
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        scorecard.Add(Spec.Where<Applicant>(a => a.IsVip).OnlyWhen(() =>
        {
            built = other.ToExpression().ToString();
            return true;
        }), 5, "Vip");

        _ = scorecard.AtLeast(10).ToExpression();

        built.ShouldNotBeNull();
        built.ShouldNotContain("Asked");
        built.ShouldContain("HasDegree");
    }

    // Stacked wrapped tiers evaluated in memory. A Xor is evaluated through its expression, so a tier's expression is
    // built while an outer tier is evaluated: it holds that outer tier, so it is evaluated through IsSatisfiedBy and
    // agrees with the expression path.
    [Theory]
    [InlineData("named")]
    [InlineData("xor")]
    public void Three_Wrapped_Tiers_Should_Agree_On_Both_Paths(string shape)
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> never = Spec.Where<Applicant>(a => a.Name == "nobody");
        ISpecification<Applicant> t15 = scorecard.AtLeast(15);
        ISpecification<Applicant> t20 = scorecard.AtLeast(20);
        ISpecification<Applicant> t25 = scorecard.AtLeast(25);
        foreach ((ISpecification<Applicant> tier, string name) in new[] { (t15, "Tier 15"), (t20, "Tier 20"), (t25, "Tier 25") })
            scorecard.Add(shape == "named" ? tier.Named(name) : tier.Xor(never), 5, name);

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        foreach (ISpecification<Applicant> tier in new[] { t15, t20, t25 })
            tier.IsSatisfiedBy(applicant).ShouldBe(new[] { applicant }.AsQueryable().Any(tier.ToExpression()));

        t25.IsSatisfiedBy(applicant).ShouldBeTrue();
        scorecard.Score(applicant).ShouldBe(30);
    }

    // A condition of a tier asks the outer threshold about the object it is evaluating, while the tier's expression is
    // built during that evaluation (a Xor evaluates through its expression): the condition's criterion is left out of
    // the tier, as when the tier is evaluated in memory.
    [Fact]
    public void A_Tier_Condition_Asking_The_Outer_Threshold_During_Its_Evaluation_Should_Agree()
    {
        Applicant applicant = new() { Experience = 7 };
        ISpecification<Applicant> outer = null!;
        Scorecard<Applicant> inner = Scorecard.For<Applicant>()
            .Add(Spec.Where<Applicant>(a => a.HasDegree).OnlyWhen(() => outer.IsSatisfiedBy(applicant)), 5, "Degree, when qualified")
            .Add(a => a.Experience >= 5, 5, "Experienced");
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(inner.AtLeast(5).Xor(Spec.Where<Applicant>(a => a.Name == "nobody")), 5, "Inner tier");
        outer = scorecard.AtLeast(15);

        (bool inMemory, bool byExpression, double score) = Measure(scorecard, outer, applicant);

        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
        score.ShouldBe(15);
    }

    // A criterion satisfied through an unrelated tier, whose other operand's condition asks the threshold about the
    // object it is measuring: looking for the thresholds the criterion holds asks again, so the criterion is left out.
    [Fact]
    public void A_Criterion_Whose_Expression_Asks_The_Threshold_Again_Should_Be_Left_Out_In_Memory()
    {
        Applicant applicant = new() { Experience = 7 };
        ISpecification<Applicant> other = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 5, "Experienced").AtLeast(5);
        ISpecification<Applicant> qualified = null!;
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(other.Or(Spec.Where<Applicant>(a => a.HasDegree).OnlyWhen(() => qualified.IsSatisfiedBy(applicant))), 5, "Other tier")
            .Add(a => a.Experience >= 5, 15, "Experienced");
        qualified = scorecard.AtLeast(20);

        qualified.IsSatisfiedBy(applicant).ShouldBeFalse();
        scorecard.Score(applicant).ShouldBe(20);
    }
}
