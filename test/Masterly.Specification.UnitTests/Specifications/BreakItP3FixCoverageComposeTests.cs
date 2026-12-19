using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageComposeTests
{
    private sealed class Node
    {
        public int Rank { get; init; }
        public List<Node> Children { get; init; } = [];
        public Expression<Func<Node, bool>>? Rule { get; init; }
    }

    private sealed class Holder
    {
        public Expression<Func<Node, bool>>? Predicate;
        public Expression<Func<Node, bool>>? Property { get; init; }
    }

    [Fact]
    public void Composing_Unrelated_Lambdas_Should_Keep_The_First_Lambdas_Parameter()
    {
        Expression<Func<Node, bool>> first = n => n.Rank > 1;
        Expression<Func<Node, bool>> second = n => n.Rank < 9;

        Expression<Func<Node, bool>> composed = first.And(second);

        composed.Parameters[0].ShouldBeSameAs(first.Parameters[0]);
        composed.Compile()(new Node { Rank = 5 }).ShouldBeTrue();
    }

    [Fact]
    public void Composing_With_A_Constant_Lambda_That_Declares_The_First_Parameter_Should_Use_A_Fresh_Parameter()
    {
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        MethodInfo any = typeof(Queryable).GetMethods().Single(m => m.Name == nameof(Queryable.Any) && m.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(Node));
        MethodInfo asQueryable = typeof(Queryable).GetMethods().Single(m => m.Name == nameof(Queryable.AsQueryable) && m.IsGenericMethod)
            .MakeGenericMethod(typeof(Node));
        ParameterExpression outer = Expression.Parameter(typeof(Node), "o");
        Expression children = Expression.Call(asQueryable, Expression.Property(outer, nameof(Node.Children)));
        Expression<Func<Node, bool>> hasHighChild = Expression.Lambda<Func<Node, bool>>(
            Expression.Call(any, children, Expression.Constant(high)), outer);

        Expression<Func<Node, bool>> composed = high.Or(hasHighChild);

        composed.Parameters[0].ShouldNotBeSameAs(high.Parameters[0]);
        composed.Compile()(new Node { Rank = 1, Children = [new Node { Rank = 7 }] }).ShouldBeTrue();
    }

    [Fact]
    public void Composing_With_A_Lambda_Read_From_A_Closure_Should_Use_A_Fresh_Parameter()
    {
        Holder holder = new();
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        holder.Predicate = high;
        Expression<Func<Node, bool>> hasHighChild = n => n.Children.AsQueryable().Any(holder.Predicate!);

        Expression<Func<Node, bool>> composed = high.And(hasHighChild);

        composed.Parameters[0].ShouldNotBeSameAs(high.Parameters[0]);
        composed.Compile()(new Node { Rank = 6, Children = [new Node { Rank = 7 }] }).ShouldBeTrue();
    }

    [Fact]
    public void Lambdas_That_Cannot_Be_Read_Without_Running_Code_Should_Not_Force_A_Fresh_Parameter()
    {
        Holder empty = new();
        Holder withProperty = new() { Property = n => n.Rank > 5 };
        Expression<Func<Node, bool>> first = n => n.Rank > 1;
        Expression<Func<Node, bool>> nullField = n => empty.Predicate != null;
        Expression<Func<Node, bool>> property = n => withProperty.Property != null;
        Expression<Func<Node, bool>> fromParameter = n => n.Rule != null;

        first.And(nullField).Parameters[0].ShouldBeSameAs(first.Parameters[0]);
        first.And(property).Parameters[0].ShouldBeSameAs(first.Parameters[0]);
        first.And(fromParameter).Parameters[0].ShouldBeSameAs(first.Parameters[0]);
    }

    [Fact]
    public void A_Long_Chain_Folded_One_Operand_At_A_Time_Should_Compose_In_Linear_Time()
    {
        Expression<Func<Node, bool>> chain = n => n.Rank == 0;
        for (int i = 1; i < 5000; i++)
        {
            int value = i;
            chain = chain.Or(n => n.Rank == value);
        }

        chain.Compile()(new Node { Rank = 4999 }).ShouldBeTrue();

        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        Specification<Node> any = (Specification<Node>)Specifications.AnyOf(Enumerable.Range(0, 5000).Select(id => Spec.Where<Node>(n => n.Rank == id)).ToList());
        any.IsSatisfiedBy(new Node { Rank = 3 }).ShouldBeTrue();
        any.IsSatisfiedBy(new Node { Rank = 4 }).ShouldBeTrue();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }
}
