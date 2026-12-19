using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageComposeTests
{
    private sealed class Node
    {
        public int Rank { get; init; }
        public string Name { get; init; } = "";
        public IEnumerable<Node> Children { get; init; } = [];
    }

    private sealed class Holder
    {
        public IEnumerable<Node> Nodes { get; init; } = [];
        public string Prefix { get; init; } = "";
    }

    [Fact]
    public void A_Sequence_Read_Through_A_Property_Should_Give_The_Merge_A_Fresh_Parameter()
    {
        Holder holder = new() { Nodes = [new Node { Rank = 7 }] };
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        Expression<Func<Node, bool>> anyHigh = n => holder.Nodes.Any(h => h.Rank > n.Rank);

        Expression<Func<Node, bool>> merged = high.And(anyHigh);

        merged.Parameters[0].ShouldNotBeSameAs(high.Parameters[0]);
        merged.Compile()(new Node { Rank = 6 }).ShouldBeTrue();
    }

    [Fact]
    public void A_Sequence_That_Depends_On_The_Parameter_Or_Is_Not_An_Interface_Should_Keep_The_First_Parameter()
    {
        Holder holder = new() { Prefix = "a" };
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        Expression<Func<Node, bool>> hasHighChild = n => n.Children.Any(c => c.Rank > 5);
        Expression<Func<Node, bool>> named = n => n.Name.StartsWith(holder.Prefix);

        Expression<Func<Node, bool>> merged = high.And(hasHighChild).Or(named);

        merged.Parameters[0].ShouldBeSameAs(high.Parameters[0]);
        merged.Compile()(new Node { Rank = 6, Children = [new Node { Rank = 7 }] }).ShouldBeTrue();
        merged.Compile()(new Node { Rank = 1, Name = "b" }).ShouldBeFalse();
    }
}
