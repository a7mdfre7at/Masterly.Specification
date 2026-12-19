using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7, scorecard-memoize: a memoized composite of a tier, asked while ANOTHER threshold's expression is
/// being built (no evaluation is running), caches the answer the enclosing build cut.
/// </summary>
public class BreakItP7MemoizedBuildContextTests(ITestOutputHelper output)
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }
    }

    private sealed record Setup(ISpecification<Applicant> Senior, ISpecification<Applicant> TopVip, ISpecification<Applicant> Memoized, Applicant Manager);

    // seniority: 10 for experience; the tier "senior" is at 10.
    // standing: 10 for a degree, 5 for being senior; "top" is at 15.
    // seniority also has a criterion whose condition asks the memoized "top VIP" about the manager.
    private static Setup Build()
    {
        Applicant manager = new() { Experience = 9, HasDegree = true, IsVip = true };

        Scorecard<Applicant> seniority = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 10, "Experienced");
        ISpecification<Applicant> senior = seniority.AtLeast(10);

        Scorecard<Applicant> standing = Scorecard.For<Applicant>().Add(a => a.HasDegree, 10, "Degree");
        standing.Add(senior, 5, "Senior");
        ISpecification<Applicant> topVip = standing.AtLeast(15).And(Spec.Where<Applicant>(a => a.IsVip));
        ISpecification<Applicant> memoized = topVip.Memoized();

        seniority.Add(Spec.Where<Applicant>(a => a.HasDegree).OnlyWhen(() => memoized.IsSatisfiedBy(manager)), 5, "Degree, when the manager is a top VIP");

        return new Setup(senior, topVip, memoized, manager);
    }

    [Fact]
    public void Memoized_Tier_Composite_Should_Answer_The_Same_Whether_Or_Not_An_Expression_Was_Built_First()
    {
        // Asked first.
        Setup first = Build();
        bool askedFirst = first.Memoized.IsSatisfiedBy(first.Manager);

        // Asked for the first time by the condition, while the other threshold's expression is built (for a query, say).
        Setup second = Build();
        _ = second.Senior.ToExpression();
        bool askedAfterABuild = second.Memoized.IsSatisfiedBy(second.Manager);
        bool plainAfterABuild = second.TopVip.IsSatisfiedBy(second.Manager);

        output.WriteLine($"memoized asked first {askedFirst}; memoized after ToExpression() of the other threshold {askedAfterABuild}; the plain composite then {plainAfterABuild}");

        askedFirst.ShouldBeTrue();
        plainAfterABuild.ShouldBeTrue();
        askedAfterABuild.ShouldBe(plainAfterABuild);
    }
}
