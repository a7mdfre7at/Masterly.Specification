using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 2: probes whether the second in-memory evaluation of a large composite, which compares
/// the new expression with the cached one by recursion, fails where 2.0 (Compile() on every call) did not.
/// Each step appends to a log file, because a stack overflow kills the test host.
/// </summary>
public class BreakItP2DeepCompositionTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    [Fact]
    public void AnyOf_Over_1000_Specifications_Should_Survive_A_Second_Evaluation() => Evaluate(1000);

    [Fact]
    public void AnyOf_Over_1500_Specifications_Should_Survive_A_Second_Evaluation() => Evaluate(1500);

    [Fact]
    public void AnyOf_Over_2000_Specifications_Should_Survive_A_Second_Evaluation() => Evaluate(2000);

    [Fact]
    public void AnyOf_Over_2500_Specifications_Should_Survive_A_Second_Evaluation() => Evaluate(2500);

    [Fact]
    public void AnyOf_Over_5000_Specifications_Should_Survive_A_Second_Evaluation() => Evaluate(5000);

    private static void Evaluate(int count)
    {
        List<ISpecification<Row>> byId = Enumerable.Range(0, count)
            .Select(id => Spec.Where<Row>(r => r.Id == id))
            .ToList();
        ISpecification<Row> anyOfThem = Specifications.AnyOf(byId);

        string log = Path.Combine(Path.GetTempPath(), "bi-p2-composition-and-caching-a-deep-" + count + "-" + Environment.ProcessId + ".log");
        File.WriteAllLines(log, ["built"]);

        // What 2.0 did on every call: build the expression and compile it. Twice, as two calls would.
        anyOfThem.ToExpression().Compile()(new Row { Id = count - 1 }).ShouldBeTrue();
        File.AppendAllLines(log, ["2.0-style call 1 done"]);
        anyOfThem.ToExpression().Compile()(new Row { Id = -1 }).ShouldBeFalse();
        File.AppendAllLines(log, ["2.0-style call 2 done"]);

        // 3.0: the first call compiles, the second compares the new tree with the cached one.
        anyOfThem.IsSatisfiedBy(new Row { Id = count - 1 }).ShouldBeTrue();
        File.AppendAllLines(log, ["3.0 call 1 done"]);
        anyOfThem.IsSatisfiedBy(new Row { Id = -1 }).ShouldBeFalse();
        File.AppendAllLines(log, ["3.0 call 2 done"]);
    }
}
