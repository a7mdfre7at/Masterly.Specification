using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it follow-ups, integration: building a long run's expression on a stack that is nearly used up.</summary>
public class BreakItFollowupIntegrationStackTests
{
    private sealed class Applicant
    {
        public int Experience { get; set; }
    }

    // Recurses until the stack runs low, as Scorecard does while it follows a long chain, then runs the action there.
    private static int RunWithTheStackLow(Action action)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            action();
            return 0;
        }

        return RunWithTheStackLow(action) + 1;
    }

    // A run of 2,000 is joined as two left-deep halves of 1,000; joining them walks the second half, 1,000 deep.
    [Fact]
    public void ToExpression_Of_A_Long_And_Run_Should_Not_Overflow_A_Stack_That_Is_Nearly_Used_Up()
    {
        ISpecification<Applicant> chain = Spec.Where<Applicant>(a => a.Experience >= 0);
        for (int i = 1; i < 2_000; i++)
            chain = chain.And(Spec.Where<Applicant>(a => a.Experience >= 0));

        Expression<Func<Applicant, bool>>? expression = null;
        RunWithTheStackLow(() => expression = chain.ToExpression());

        new[] { new Applicant { Experience = 1 }, new Applicant { Experience = -1 } }.AsQueryable().Count(expression!).ShouldBe(1);
    }

    [Fact]
    public void ToExpression_Of_A_Long_Or_Run_Should_Not_Overflow_A_Stack_That_Is_Nearly_Used_Up()
    {
        ISpecification<Applicant> chain = Spec.Where<Applicant>(a => a.Experience == 0);
        for (int i = 1; i < 2_000; i++)
        {
            int value = i;
            chain = chain.Or(Spec.Where<Applicant>(a => a.Experience == value));
        }

        Expression<Func<Applicant, bool>>? expression = null;
        RunWithTheStackLow(() => expression = chain.ToExpression());

        new[] { new Applicant { Experience = 1_999 }, new Applicant { Experience = -1 } }.AsQueryable().Count(expression!).ShouldBe(1);
    }
}
