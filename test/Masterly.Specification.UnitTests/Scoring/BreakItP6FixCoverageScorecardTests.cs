using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageScorecardTests
{
    private sealed class Item
    {
        public bool A { get; set; }
    }

    [Fact]
    public void Threshold_Should_Agree_With_Its_Expression_When_A_Penalty_Compiles_A_Negated_Tier_While_It_Is_Evaluated()
    {
        Scorecard<Item> card = Scorecard.For<Item>();
        Scorecard<Item> other = Scorecard.For<Item>();
        ISpecification<Item> threshold = card.AtLeast(3);
        ISpecification<Item> tier = other.AtLeast(5);
        ISpecification<Item> notTier = tier.Not();
        other.Add(threshold, 5, "Reaches the threshold");
        card.Add(Spec.Where<Item>(x => notTier.IsSatisfiedBy(x)), -5, "Not in the tier");
        card.Add(x => x.A, 3, "A");

        Item item = new() { A = true };

        bool byExpression = new[] { item }.AsQueryable().Any(threshold.ToExpression());

        threshold.IsSatisfiedBy(item).ShouldBe(byExpression);
    }
}
