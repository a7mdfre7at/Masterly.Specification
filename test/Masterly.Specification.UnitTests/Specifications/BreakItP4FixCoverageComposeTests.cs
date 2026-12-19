using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP4FixCoverageComposeTests
{
    private sealed class Node
    {
        public int Rank { get; init; }
        public List<Node> Children { get; init; } = [];
    }

    private sealed class Rules
    {
        public Expression<Func<Node, bool>> High { get; init; } = null!;
    }

    private static readonly List<Node> Pool = [new() { Rank = 7 }];

    private static IQueryable<Node> Query() => Pool.AsQueryable();

    [Fact]
    public void A_Lambda_Passed_As_A_Value_Should_Give_Every_Merge_A_Fresh_Parameter()
    {
        Rules rules = new() { High = n => n.Rank > 5 };
        Expression<Func<Node, bool>> hasHighChild = n => n.Children.AsQueryable().Any(rules.High);

        Expression<Func<Node, bool>> merged = rules.High.And(hasHighChild);
        Expression<Func<Node, bool>> chain = merged.Or(hasHighChild);

        merged.Parameters[0].ShouldNotBeSameAs(rules.High.Parameters[0]);
        chain.Parameters[0].ShouldNotBeSameAs(merged.Parameters[0]);
        chain.Compile()(new Node { Rank = 1, Children = [new Node { Rank = 7 }] }).ShouldBeTrue();
        merged.Compile()(new Node { Rank = 1, Children = [new Node { Rank = 7 }] }).ShouldBeFalse();
    }

    [Fact]
    public void Queries_Should_Force_A_Fresh_Parameter_Only_When_The_Provider_Evaluates_Them()
    {
        Expression<Func<Node, bool>> first = n => n.Rank > 1;
        IQueryable<Node> captured = Query();
        Expression<Func<Node, bool>> builtInPlace = n => n.Children.AsQueryable().Any(m => m.Rank > 5);
        Expression<Func<Node, bool>> fromCapture = n => captured.Any(m => m.Rank > n.Rank);
        Expression<Func<Node, bool>> fromMethod = n => Query().Any(m => m.Rank > n.Rank);

        first.And(builtInPlace).Parameters[0].ShouldBeSameAs(first.Parameters[0]);
        first.And(fromCapture).Parameters[0].ShouldNotBeSameAs(first.Parameters[0]);
        first.And(fromMethod).Parameters[0].ShouldNotBeSameAs(first.Parameters[0]);
        first.And(fromMethod).Compile()(new Node { Rank = 3 }).ShouldBeTrue();
    }
}
