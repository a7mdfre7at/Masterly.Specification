using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 3, area composition-p2-fixes: the AsOf tests, which belong to the time-travel lane.
/// </summary>
public class BreakItP3AsOfFollowsTests
{
    private sealed class Node
    {
        public int Value { get; set; }
        public string? Name { get; set; }
        public DateTime Expires { get; set; }
        public Node? Parent { get; set; }
        public List<Node> Children { get; set; } = [];
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void AsOf_Should_Keep_Following_OnlyWhen()
    {
        DateTimeOffset now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        bool enforce = true;
        ISpecification<Node> expired = Temporal<Node>.For(n => n.Expires, new FixedClock(now)).InThePast().OnlyWhen(() => enforce);

        ISpecification<Node> lastYear = expired.AsOf(now.AddYears(-1));
        Node node = new() { Expires = now.UtcDateTime.AddMonths(-1) };

        // A year earlier the node had not expired yet.
        lastYear.IsSatisfiedBy(node).ShouldBeFalse();

        enforce = false;

        // The rule is switched off: the original passes everything, and so should its view at another time.
        expired.IsSatisfiedBy(node).ShouldBeTrue();
        lastYear.IsSatisfiedBy(node).ShouldBeTrue();
    }

    [Fact]
    public void AsOf_Should_Still_Travel_In_Time_When_The_Rule_Was_Switched_Off_While_It_Was_Called()
    {
        DateTimeOffset now = new(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        bool enforce = false;
        ISpecification<Node> expired = Temporal<Node>.For(n => n.Expires, new FixedClock(now)).InThePast().OnlyWhen(() => enforce);

        // Called while the rule is off: there is no clock in the expression at this moment.
        ISpecification<Node> lastYear = expired.AsOf(now.AddYears(-1));
        Node node = new() { Expires = now.UtcDateTime.AddMonths(-1) };

        enforce = true;

        // Now it has expired, a year earlier it had not.
        expired.IsSatisfiedBy(node).ShouldBeTrue();
        lastYear.IsSatisfiedBy(node).ShouldBeFalse();
    }
}
