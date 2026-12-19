using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP6FixCoverageComposeFoldTests
{
    private sealed class Node
    {
        public int Rank { get; init; }
        public List<Node> Children { get; init; } = [];
    }

    private sealed class Holder
    {
        public Expression<Func<Node, bool>>? Predicate;
        public Expression<Func<Node, bool>> Property { get; init; } = n => n.Rank > 5;
    }

    private static readonly List<Node> Pool = [new() { Rank = 7 }];

    [Fact]
    public void A_Merged_Lambdas_Parameter_Should_Be_Reused_When_Every_Value_Passed_Can_Be_Read()
    {
        IQueryable<Node> pool = Pool.AsQueryable();
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        Expression<Func<Node, bool>> merged = high.Or(n => pool.Any(m => m.Rank > n.Rank));

        Expression<Func<Node, bool>> chain = merged.Or(n => pool.Any(m => m.Rank == n.Rank));

        merged.Parameters[0].ShouldNotBeSameAs(high.Parameters[0]);
        chain.Parameters[0].ShouldBeSameAs(merged.Parameters[0]);
        chain.Compile()(new Node { Rank = 9 }).ShouldBeTrue();
    }

    [Fact]
    public void A_Merged_Lambda_Passed_Back_Through_A_Field_Or_A_Query_Should_Give_A_Fresh_Parameter()
    {
        IQueryable<Node> pool = Pool.AsQueryable();
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        Expression<Func<Node, bool>> merged = high.Or(n => pool.Any(m => m.Rank > n.Rank));
        Holder holder = new() { Predicate = merged };
        IQueryable<Node> filtered = pool.Where(merged);
        IQueryable<Node> unreadable = pool.Where(n => n.Children.AsQueryable().Any(holder.Property));

        Expression<Func<Node, bool>> viaField = merged.Or(n => n.Children.AsQueryable().Any(holder.Predicate!));
        Expression<Func<Node, bool>> viaQuery = merged.Or(n => filtered.Any(m => m.Rank == n.Rank));
        Expression<Func<Node, bool>> viaQueryProperty = merged.Or(n => unreadable.Any(m => m.Rank == n.Rank));

        viaField.Parameters[0].ShouldNotBeSameAs(merged.Parameters[0]);
        viaQuery.Parameters[0].ShouldNotBeSameAs(merged.Parameters[0]);
        viaQueryProperty.Parameters[0].ShouldNotBeSameAs(merged.Parameters[0]);
        viaField.Compile()(new Node { Rank = 1, Children = [new Node { Rank = 6 }] }).ShouldBeTrue();
        viaQuery.Compile()(new Node { Rank = 7 }).ShouldBeTrue();
        viaQueryProperty.Compile()(new Node { Rank = 7 }).ShouldBeTrue();
    }
}
