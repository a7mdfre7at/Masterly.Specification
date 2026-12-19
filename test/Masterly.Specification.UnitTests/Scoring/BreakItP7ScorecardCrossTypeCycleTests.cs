using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7, scorecard-memoize: two scorecards rewarding each other's thresholds, over two entity types.
/// The criterion that closes the cycle should be the one left out, as it is when both scorecards score one type.
/// </summary>
public class BreakItP7ScorecardCrossTypeCycleTests(ITestOutputHelper output)
{
    private sealed class Person
    {
        public int Experience { get; set; }
        public Company? Company { get; set; }
        public Person? Partner { get; set; }
        public int Revenue { get; set; }
    }

    private sealed class Company
    {
        public int Revenue { get; set; }
        public Person? Owner { get; set; }
    }

    // Person: 10 for experience, 5 for owning a good company; a good person has 15.
    // Company: 5 when its owner is a good person, 10 for revenue; a good company has 10.
    private (bool InMemory, bool ByExpression, double Score) TwoTypes(bool bonusFirst)
    {
        Scorecard<Person> people = Scorecard.For<Person>().Add(p => p.Experience >= 5, 10, "Experienced");
        ISpecification<Person> goodPerson = people.AtLeast(15);

        Scorecard<Company> companies = Scorecard.For<Company>();
        if (!bonusFirst)
            companies.Add(c => c.Revenue > 100, 10, "Revenue");
        companies.Add(c => c.Owner != null && goodPerson.IsSatisfiedBy(c.Owner), 5, "Owned by a good person");
        if (bonusFirst)
            companies.Add(c => c.Revenue > 100, 10, "Revenue");
        ISpecification<Company> goodCompany = companies.AtLeast(10);

        people.Add(p => p.Company != null && goodCompany.IsSatisfiedBy(p.Company), 5, "Owns a good company");

        Person owner = new() { Experience = 7 };
        Company company = new() { Revenue = 500, Owner = owner };
        owner.Company = company;

        // The company has 10 for its revenue alone, so it is good whatever its owner is.
        goodCompany.IsSatisfiedBy(company).ShouldBeTrue();

        return (goodPerson.IsSatisfiedBy(owner), new[] { owner }.AsQueryable().Any(goodPerson.ToExpression()), people.Score(owner));
    }

    // Control: the same two scorecards over one type.
    private (bool InMemory, bool ByExpression, double Score) OneType(bool bonusFirst)
    {
        Scorecard<Person> people = Scorecard.For<Person>().Add(p => p.Experience >= 5, 10, "Experienced");
        ISpecification<Person> goodPerson = people.AtLeast(15);

        Scorecard<Person> companies = Scorecard.For<Person>();
        if (!bonusFirst)
            companies.Add(c => c.Revenue > 100, 10, "Revenue");
        companies.Add(c => c.Partner != null && goodPerson.IsSatisfiedBy(c.Partner), 5, "Owned by a good person");
        if (bonusFirst)
            companies.Add(c => c.Revenue > 100, 10, "Revenue");
        ISpecification<Person> goodCompany = companies.AtLeast(10);

        people.Add(p => p.Partner != null && goodCompany.IsSatisfiedBy(p.Partner), 5, "Owns a good company");

        Person owner = new() { Experience = 7 };
        Person company = new() { Revenue = 500, Partner = owner };
        owner.Partner = company;

        goodCompany.IsSatisfiedBy(company).ShouldBeTrue();

        return (goodPerson.IsSatisfiedBy(owner), new[] { owner }.AsQueryable().Any(goodPerson.ToExpression()), people.Score(owner));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Control_Two_Scorecards_Of_One_Type_Rewarding_Each_Other_Should_Count_The_Good_Company(bool bonusFirst)
    {
        (bool inMemory, bool byExpression, double score) = OneType(bonusFirst);
        output.WriteLine($"bonus first {bonusFirst}: Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}");

        score.ShouldBe(15);
        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Two_Scorecards_Of_Two_Types_Rewarding_Each_Other_Should_Count_The_Good_Company(bool bonusFirst)
    {
        (bool inMemory, bool byExpression, double score) = TwoTypes(bonusFirst);
        output.WriteLine($"bonus first {bonusFirst}: Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}");

        score.ShouldBe(15);
        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
    }
}
