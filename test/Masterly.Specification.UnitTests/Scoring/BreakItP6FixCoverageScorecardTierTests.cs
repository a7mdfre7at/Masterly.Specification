using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageScorecardTierTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    [Fact]
    public void Tiers_Combined_On_The_Right_Of_And_Should_Score_Like_Plain_Tiers()
    {
        Scorecard<Applicant> plain = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        Scorecard<Applicant> combined = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
        ISpecification<Applicant> any = Spec.Where<Applicant>(a => a.Experience >= 0);
        for (int i = 0; i < 4; i++)
        {
            plain.Add(plain.AtLeast(15 + 5 * i), 5, $"Tier {i + 1}");
            combined.Add(any.And(combined.AtLeast(15 + 5 * i)), 5, $"Tier {i + 1}");
        }

        Applicant[] applicants = [new() { Experience = 7, HasDegree = true }, new() { Experience = 7 }, new() { HasDegree = true }];

        applicants.AsQueryable().Select(combined.ToExpression()).ShouldBe(applicants.AsQueryable().Select(plain.ToExpression()));
        applicants.Select(combined.Score).ShouldBe([35d, 10d, 5d]);
    }
}
