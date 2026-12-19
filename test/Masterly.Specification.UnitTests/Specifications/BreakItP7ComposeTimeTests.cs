using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 7, area expression-building: composing is claimed to take linear time. Two shapes do not:
/// a chain nested on the right (next.And(rest)), and a chain whose operands read a sequence through a property
/// typed as an interface. Each test compares the slow shape with the same chain in the shape that is linear,
/// built and timed in the same process, so load on the machine affects both sides.
/// </summary>
[Collection("BreakItP7ComposeTime")]
public class BreakItP7ComposeTimeTests(ITestOutputHelper output)
{
    private sealed class Row
    {
        public int Id { get; set; }
        public int Rank { get; set; }
    }

    private sealed class Filter
    {
        public IReadOnlyCollection<int> Ids { get; init; } = [];
    }

    private static ISpecification<Row> RightNested(int n, Func<ISpecification<Row>, ISpecification<Row>, ISpecification<Row>> op)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id != -1);
        for (int i = 0; i < n; i++)
        {
            int k = i;
            spec = op(Spec.Where<Row>(r => r.Id != -k - 2), spec);
        }

        return spec;
    }

    private static ISpecification<Row> LeftNested(int n, Func<ISpecification<Row>, ISpecification<Row>, ISpecification<Row>> op)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id != -1);
        for (int i = 0; i < n; i++)
        {
            int k = i;
            spec = op(spec, Spec.Where<Row>(r => r.Id != -k - 2));
        }

        return spec;
    }

    private long Milliseconds(string label, Action action)
    {
        action(); // warm up
        Stopwatch watch = Stopwatch.StartNew();
        action();
        watch.Stop();
        output.WriteLine($"{label}: {watch.ElapsedMilliseconds} ms");
        return watch.ElapsedMilliseconds;
    }

    // ---- right-nested chains ----

    [Fact]
    public void Control_A_Left_Nested_And_Chain_Builds_In_Linear_Time()
    {
        long small = Milliseconds("left And 2000", () => LeftNested(2000, (a, b) => a.And(b)).ToExpression());
        long large = Milliseconds("left And 8000", () => LeftNested(8000, (a, b) => a.And(b)).ToExpression());

        large.ShouldBeLessThan(8 * small + 200);
    }

    [Fact]
    public void ToExpression_Of_A_Right_Nested_And_Chain_Should_Take_Time_In_Proportion_To_Its_Length()
    {
        ISpecification<Row> small = RightNested(1000, (a, b) => a.And(b));
        ISpecification<Row> large = RightNested(4000, (a, b) => a.And(b));
        ISpecification<Row> leftLarge = LeftNested(4000, (a, b) => a.And(b));

        long left = Milliseconds("left  And 4000", () => leftLarge.ToExpression());
        long at1000 = Milliseconds("right And 1000", () => small.ToExpression());
        long at4000 = Milliseconds("right And 4000", () => large.ToExpression());

        // Four times the operands: linear is about 4x, quadratic about 16x.
        at4000.ShouldBeLessThan(8 * at1000 + 200, "four times the operands took more than eight times as long");
        at4000.ShouldBeLessThan(50 * left + 500, "the same operands nested on the right took over 50 times as long as nested on the left");
    }

    [Fact]
    public void ToExpression_Of_A_Right_Nested_Implies_Chain_Should_Take_Time_In_Proportion_To_Its_Length()
    {
        ISpecification<Row> small = RightNested(1000, (a, b) => a.Implies(b));
        ISpecification<Row> large = RightNested(4000, (a, b) => a.Implies(b));
        ISpecification<Row> leftLarge = LeftNested(4000, (a, b) => a.Implies(b));

        long left = Milliseconds("left  Implies 4000", () => leftLarge.ToExpression());
        long at1000 = Milliseconds("right Implies 1000", () => small.ToExpression());
        long at4000 = Milliseconds("right Implies 4000", () => large.ToExpression());

        at4000.ShouldBeLessThan(8 * at1000 + 200, "four times the operands took more than eight times as long");
        at4000.ShouldBeLessThan(50 * left + 500, "the same operands nested on the right took over 50 times as long as nested on the left");
    }

    // IsSatisfiedBy calls ToExpression() on every evaluation, so the cost is paid per object.
    [Fact]
    public void IsSatisfiedBy_Of_A_Right_Nested_Chain_Of_1000_Operands_Should_Cost_About_What_The_Left_Nested_One_Costs()
    {
        ISpecification<Row> right = RightNested(1000, (a, b) => a.And(b));
        ISpecification<Row> left = LeftNested(1000, (a, b) => a.And(b));
        List<Row> rows = [.. Enumerable.Range(0, 20).Select(i => new Row { Id = i })];
        right.IsSatisfiedBy(rows[0]).ShouldBeTrue();
        left.IsSatisfiedBy(rows[0]).ShouldBeTrue();

        long leftTime = Milliseconds("left  1000 x 20 rows", () => rows.Count(left.IsSatisfiedBy).ShouldBe(20));
        long rightTime = Milliseconds("right 1000 x 20 rows", () => rows.Count(right.IsSatisfiedBy).ShouldBe(20));

        rightTime.ShouldBeLessThan(20 * leftTime + 500);
    }

    // ---- operands that read a sequence through a property typed as an interface ----

    private static ISpecification<Row> Alternating(int n, bool throughProperty)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id != -1);
        for (int i = 0; i < n; i++)
        {
            Filter filter = new() { Ids = [i] };
            IReadOnlyCollection<int> ids = filter.Ids;
            ISpecification<Row> operand = throughProperty
                ? Spec.Where<Row>(r => r.Rank == 3 && filter.Ids.Contains(r.Id))
                : Spec.Where<Row>(r => r.Rank == 3 && ids.Contains(r.Id));
            spec = i % 2 == 0 ? spec.Or(operand) : spec.And(operand);
        }

        return spec;
    }

    [Fact]
    public void Control_A_Fold_Of_Operands_Reading_A_Captured_Collection_Builds_In_Linear_Time()
    {
        long small = Milliseconds("local 1000", () => Alternating(1000, false).ToExpression());
        long large = Milliseconds("local 4000", () => Alternating(4000, false).ToExpression());

        large.ShouldBeLessThan(8 * small + 200);
    }
}
