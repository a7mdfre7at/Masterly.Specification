using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// The And / Or / Xor composites walk a left-nested chain in a loop (BI-6.1). The walk unwraps only the library's own
/// class: a user-defined subclass on the spine keeps its ToExpression() override.
/// </summary>
public class BreakItP6FixCoverageCompositeChainTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static readonly ISpecification<Row> Never = Spec.Where<Row>(r => r.Id < 0);

    private static readonly ISpecification<Row> IsOne = Spec.Where<Row>(r => r.Id == 1);

    private static readonly ISpecification<Row> IsTwo = Spec.Where<Row>(r => r.Id == 2);

    private static readonly Row One = new() { Id = 1 };

    private sealed class NeverAnd(ISpecification<Row> left, ISpecification<Row> right) : AndSpecification<Row>(left, right)
    {
        public override Expression<Func<Row, bool>> ToExpression() => r => false;
    }

    private sealed class AlwaysOr(ISpecification<Row> left, ISpecification<Row> right) : OrSpecification<Row>(left, right)
    {
        public override Expression<Func<Row, bool>> ToExpression() => r => true;
    }

    private sealed class NeverXor(ISpecification<Row> left, ISpecification<Row> right) : XorSpecification<Row>(left, right)
    {
        public override Expression<Func<Row, bool>> ToExpression() => r => false;
    }

    [Fact]
    public void And_Chain_Should_Keep_The_Override_Of_A_Subclass_On_Its_Spine()
    {
        // Unwrapped, the subclass would read IsOne && IsOne and the chain would hold for One.
        new NeverAnd(IsOne, IsOne).And(IsOne).IsSatisfiedBy(One).ShouldBeFalse();
        new NeverAnd(IsOne, IsOne).And(IsOne).And(IsOne).IsSatisfiedBy(One).ShouldBeFalse();
    }

    [Fact]
    public void Or_Chain_Should_Keep_The_Override_Of_A_Subclass_On_Its_Spine()
    {
        // Unwrapped, the subclass would read Never || Never and the chain would fail for One.
        new AlwaysOr(Never, Never).Or(Never).IsSatisfiedBy(One).ShouldBeTrue();
        new AlwaysOr(Never, Never).Or(Never).Or(Never).IsSatisfiedBy(One).ShouldBeTrue();
    }

    [Fact]
    public void Xor_Chain_Should_Keep_The_Override_Of_A_Subclass_On_Its_Spine()
    {
        // Unwrapped, the subclass would read IsOne ^ IsTwo (true for One): the first chain would be true, the second false.
        new NeverXor(IsOne, IsTwo).Xor(IsTwo).IsSatisfiedBy(One).ShouldBeFalse();
        new NeverXor(IsOne, IsTwo).Xor(IsTwo).Xor(IsOne).IsSatisfiedBy(One).ShouldBeTrue();
    }
}
