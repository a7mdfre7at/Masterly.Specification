using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class CompositeRegressionTests
{
    private sealed record Item(int Value);

    // A specification whose expression follows a threshold that can change after composition.
    private sealed class AboveThreshold : Specification<Item>
    {
        public int Threshold { get; set; }

        public override Expression<Func<Item, bool>> ToExpression()
        {
            int threshold = Threshold;
            return item => item.Value > threshold;
        }
    }

    [Fact]
    public void Counting_Composites_Should_Follow_A_Child_Whose_Expression_Changes()
    {
        AboveThreshold changing = new() { Threshold = 10 };
        ISpecification<Item> always = Spec.Where<Item>(_ => true);
        Item five = new(5);

        ISpecification<Item> atLeastTwo = Specifications.AtLeast(2, changing, always);
        ISpecification<Item> atMostOne = Specifications.AtMost(1, changing, always);
        ISpecification<Item> exactlyTwo = Specifications.Exactly(2, changing, always);

        atLeastTwo.IsSatisfiedBy(five).ShouldBeFalse();
        atMostOne.IsSatisfiedBy(five).ShouldBeTrue();
        exactlyTwo.IsSatisfiedBy(five).ShouldBeFalse();

        changing.Threshold = 0;

        atLeastTwo.IsSatisfiedBy(five).ShouldBeTrue();
        atMostOne.IsSatisfiedBy(five).ShouldBeFalse();
        exactlyTwo.IsSatisfiedBy(five).ShouldBeTrue();

        foreach (ISpecification<Item> specification in new[] { atLeastTwo, atMostOne, exactlyTwo })
            specification.ToExpression().Compile()(five).ShouldBe(specification.IsSatisfiedBy(five));
    }

    [Fact]
    public void Scorecard_Score_Should_Follow_A_Criterion_Whose_Expression_Changes()
    {
        AboveThreshold changing = new() { Threshold = 10 };
        Scorecard<Item> scorecard = Scorecard.For<Item>().Add(changing, 3).Add(Spec.Where<Item>(i => i.Value > 0), 1);
        Item five = new(5);

        scorecard.Score(five).ShouldBe(1);

        changing.Threshold = 0;

        scorecard.Score(five).ShouldBe(4);
        scorecard.ToExpression().Compile()(five).ShouldBe(4);
    }
}
