using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>Coverage for BI-6.9: a memoized result that depends on an enclosing evaluation is not cached.</summary>
public class BreakItP6FixCoverageMemoizedTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    [Fact]
    public void Memoized_Tier_Evaluated_Under_A_Plain_Threshold_It_Rewards_Should_Not_Cache_The_Cut_Answer()
    {
        Scorecard<Applicant> experience = Scorecard.For<Applicant>();
        Scorecard<Applicant> education = Scorecard.For<Applicant>();
        ISpecification<Applicant> educated = education.AtLeast(5).Memoized();
        ISpecification<Applicant> experienced = experience.AtLeast(10);
        experience.Add(educated, 1, "Educated").Add(a => a.Experience >= 5, 10, "Experienced");
        education.Add(a => a.HasDegree, 5, "Degree").Add(experienced, 5, "Experienced enough");
        Applicant applicant = new() { Experience = 7 };

        experienced.IsSatisfiedBy(applicant).ShouldBeTrue();

        educated.IsSatisfiedBy(applicant).ShouldBeTrue();
        experience.Score(applicant).ShouldBe(11);
    }
}
