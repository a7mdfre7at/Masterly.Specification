using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 3: since Scorecard.AtLeast rebuilds its expression from the scorecard on every call, a
/// "bonus" criterion made from the scorecard's own threshold reads the scorecard, which reads the
/// criterion, without end. Before the pass 2 fix AtLeast was a snapshot of the criteria present when it
/// was called, so this was a well-defined scorecard.
/// </summary>
public class BreakItP3ScorecardSelfReferenceTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
        public bool HasDegree { get; set; }
    }

    /// <summary>Passes the inner specification through, and stops a runaway recursion before the stack does.</summary>
    private sealed class DepthGuard(ISpecification<Applicant> inner) : Specification<Applicant>
    {
        [ThreadStatic]
        private static int _depth;

        public override Expression<Func<Applicant, bool>> ToExpression()
        {
            if (_depth >= 100)
                throw new InvalidOperationException("ToExpression re-entered itself 100 levels deep.");

            _depth++;
            try
            {
                return inner.ToExpression();
            }
            finally
            {
                _depth--;
            }
        }
    }

    [Fact]
    public void A_Bonus_For_Reaching_A_Threshold_Should_Score()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");

        // "Five more points for anyone who already has all fifteen."
        scorecard.Add(new DepthGuard(scorecard.AtLeast(15)), 5, "Bonus");

        Applicant applicant = new() { Experience = 7, HasDegree = true };

        scorecard.Score(applicant).ShouldBe(20);
    }
}
