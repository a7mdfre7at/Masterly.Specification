using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageSpanCallTests
{
    private sealed class Item
    {
        public string[] Tags { get; init; } = [];
    }

    [Fact]
    public void Normalization_Should_Keep_The_Comparer_Of_A_Span_SequenceEqual()
    {
        string[] expected = ["A", "B"];
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Tags.SequenceEqual(expected, StringComparer.OrdinalIgnoreCase));
        Item item = new() { Tags = ["a", "b"] };

        MethodCallExpression call = spec.ToExpression().Body.ShouldBeAssignableTo<MethodCallExpression>()!;
        call.Method.DeclaringType.ShouldBe(typeof(Enumerable));
        call.Arguments.Count.ShouldBe(3);
        spec.IsSatisfiedBy(item).ShouldBeTrue();
        spec.Trace(item).IsSatisfied.ShouldBeTrue();
    }
}
