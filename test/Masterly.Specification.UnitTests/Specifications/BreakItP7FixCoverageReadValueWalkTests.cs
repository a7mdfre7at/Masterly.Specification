using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7, BI-7.8: every form And / Or can read a value through (a constant, a field chain, a cast, an array
/// element, and any nesting of them) is also walked for lambdas that declare the merged lambda's own parameter.
/// </summary>
public class BreakItP7FixCoverageReadValueWalkTests
{
    private sealed class Node
    {
        public int Rank { get; init; }
        public List<Node> Children { get; init; } = [];
    }

    private sealed class Holder
    {
        public Expression<Func<Node, bool>>? Rule;
        public Expression<Func<Node, bool>>[] Rules = [];
        public IQueryable<Node>[] Queries = [];
    }

    private struct Slot
    {
        public IQueryable<Node> Query;
    }

    private sealed class CountingHolder(IQueryable<Node>[] queries)
    {
        public int Reads { get; private set; }

        public IQueryable<Node>[] Queries
        {
            get
            {
                Reads++;
                return queries;
            }
        }
    }

    private static readonly IQueryable<Node> Pool = new List<Node> { new() { Rank = 7 } }.AsQueryable();

    private static readonly Expression<Func<Node, bool>> Merged = Merge();

    private static readonly IQueryable<Node>[] StaticQueries = [Pool.Where(Merged)];

    // Passes a captured query, so the merge gives the result a parameter of its own.
    private static Expression<Func<Node, bool>> Merge()
    {
        IQueryable<Node> pool = Pool;
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        return high.Or(n => pool.Any(m => m.Rank > n.Rank));
    }

    public static TheoryData<string> PassedBackForms => new(Forms().Keys);

    private static Dictionary<string, Expression<Func<Node, bool>>> Forms()
    {
        Expression<Func<Node, bool>>[] rules = [n => n.Rank < 0, Merged];
        Expression<Func<Node, bool>>[][] nestedRules = [[], [Merged]];
        LambdaExpression[] untypedRules = [Merged];
        object[] objects = [Merged, Pool.Where(Merged), rules, new Holder { Rule = Merged }];
        IQueryable<Node> query = Pool.Where(Merged);
        IQueryable<Node>[] queries = [query];
        IQueryable<Node>[][] nestedQueries = [[query]];
        IEnumerable<Node>[] sequences = [query];
        Holder[] holders = [new() { Rule = Merged, Rules = rules, Queries = queries }];
        Slot[] slots = [new() { Query = query }];
        int[] positions = [1, 0];
        int last = 1;
        IQueryable<Node> readsAnElement = Pool.Where(n => n.Children.AsQueryable().Any(rules[1]));
        IQueryable<Node>[] readsAnElementInAnElement = [readsAnElement];
        bool flag = true;

        return new()
        {
            ["lambda element"] = n => n.Children.AsQueryable().Any(rules[1]),
            ["lambda element, captured index"] = n => n.Children.AsQueryable().Any(rules[last]),
            ["lambda element, index from an array"] = n => n.Children.AsQueryable().Any(rules[positions[0]]),
            ["lambda element, nested arrays"] = n => n.Children.AsQueryable().Any(nestedRules[1][0]),
            ["lambda element, cast"] = n => n.Children.AsQueryable().Any((Expression<Func<Node, bool>>)untypedRules[0]),
            ["lambda element, cast from object"] = n => n.Children.AsQueryable().Any((Expression<Func<Node, bool>>)objects[0]),
            ["lambda element, cast array"] = n => n.Children.AsQueryable().Any(((Expression<Func<Node, bool>>[])objects[2])[1]),
            ["field of an element"] = n => n.Children.AsQueryable().Any(holders[0].Rule!),
            ["field of a cast element"] = n => n.Children.AsQueryable().Any(((Holder)objects[3]).Rule!),
            ["element of a field of an element"] = n => n.Children.AsQueryable().Any(holders[0].Rules[1]),
            ["query element"] = n => queries[0].Any(m => m.Rank == n.Rank),
            ["query element, nested arrays"] = n => nestedQueries[0][0].Any(m => m.Rank == n.Rank),
            ["query element, cast from object"] = n => ((IQueryable<Node>)objects[1]).Any(m => m.Rank == n.Rank),
            ["query element, cast to a sequence"] = n => ((IEnumerable<Node>)queries[0]).Any(m => m.Rank == n.Rank),
            ["query element typed as a sequence"] = n => sequences[0].Any(m => m.Rank == n.Rank),
            ["query element of a field"] = n => holders[0].Queries[0].Any(m => m.Rank == n.Rank),
            ["query field of a struct element"] = n => slots[0].Query.Any(m => m.Rank == n.Rank),
            ["query element of a static field"] = n => StaticQueries[0].Any(m => m.Rank == n.Rank),
            ["query element beside a parameter"] = n => (n.Rank > 0 ? sequences[0] : n.Children).Any(m => m.Rank == n.Rank),
            ["query element chosen by a flag"] = n => (flag ? sequences[0] : sequences[0]).Any(m => m.Rank == n.Rank),
            ["query element in a nested lambda"] = n => n.Children.Any(k => queries[0].Any(m => m.Rank == k.Rank)),
            ["query that reads a lambda element"] = n => readsAnElement.Any(m => m.Rank == n.Rank),
            ["query element that reads a lambda element"] = n => readsAnElementInAnElement[0].Any(m => m.Rank == n.Rank),
        };
    }

    [Theory]
    [MemberData(nameof(PassedBackForms))]
    public void A_Merged_Lambda_Passed_Back_Should_Give_A_Fresh_Parameter(string form)
    {
        Expression<Func<Node, bool>> operand = Forms()[form];

        Merged.And(operand).Parameters[0].ShouldNotBeSameAs(Merged.Parameters[0]);
        Merged.Or(operand).Parameters[0].ShouldNotBeSameAs(Merged.Parameters[0]);
    }

    [Fact]
    public void Elements_That_Do_Not_Declare_The_Parameter_Should_Keep_It()
    {
        IQueryable<Node>[] queries = [Pool.Where(n => n.Rank > 1), Pool.Where(Merged)];
        Expression<Func<Node, bool>>[][] rules = [[n => n.Rank > 1, Merged]];
        int[] ranks = [7];

        Expression<Func<Node, bool>> chain = Merged
            .And(n => queries[0].Any(m => m.Rank == n.Rank))
            .And(n => ranks[0] == n.Rank)
            .Or(n => n.Children.AsQueryable().Any(rules[0][0]));

        chain.Parameters[0].ShouldBeSameAs(Merged.Parameters[0]);
        chain.Compile()(new Node { Rank = 7 }).ShouldBeTrue();
        chain.Compile()(new Node { Rank = 8 }).ShouldBeFalse();
    }

    [Fact]
    public void A_Callers_Own_Lambda_Invoked_From_An_Array_Element_Should_Give_A_Fresh_Parameter()
    {
        // Expression.Invoke takes a lambda-typed expression, which is not a method argument.
        Expression<Func<Node, bool>> high = n => n.Rank > 5;
        Expression<Func<Node, bool>>[] rules = [high];
        ParameterExpression node = Expression.Parameter(typeof(Node), "n");
        Expression<Func<Node, bool>> invoked = Expression.Lambda<Func<Node, bool>>(
            Expression.Invoke(Expression.ArrayIndex(Expression.Constant(rules), Expression.Constant(0)), node), node);

        high.And(invoked).Parameters[0].ShouldNotBeSameAs(high.Parameters[0]);
    }

    [Fact]
    public void An_Array_Reached_Through_A_Property_Should_Give_A_Fresh_Parameter_Without_Running_The_Getter()
    {
        CountingHolder holder = new([Pool.Where(Merged)]);

        Expression<Func<Node, bool>> combined = Merged.And(n => holder.Queries[0].Any(m => m.Rank == n.Rank));

        combined.Parameters[0].ShouldNotBeSameAs(Merged.Parameters[0]);
        holder.Reads.ShouldBe(0);
    }
}
