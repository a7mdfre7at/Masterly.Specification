using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageAsOfTests
{
    private sealed class Item
    {
        public DateTime Expires { get; set; }
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void AsOf_Should_Reuse_Its_Rewritten_Expression_While_The_Source_Is_Unchanged()
    {
        DateTimeOffset now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        ISpecification<Item> expired = Temporal<Item>.For(i => i.Expires, new FixedClock(now)).InThePast();

        ISpecification<Item> lastYear = expired.AsOf(now.AddYears(-1));

        lastYear.ToExpression().ShouldBeSameAs(lastYear.ToExpression());
        lastYear.IsTimeDependent.ShouldBeFalse();
    }
}
