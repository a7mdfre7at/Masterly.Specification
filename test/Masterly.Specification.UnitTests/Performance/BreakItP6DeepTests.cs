using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 6, area what-if-p5-fixes: deep trees through Compile(), time travel and the what-if methods.
// D0 and D1 are controls and pass. D2 to D5 do not fail: they end the test process with a stack overflow
// (exit code 0xC00000FD), so run each one alone. BI_P6_DEPTH sets the number of operands (default 20000)
// and BI_P6_STACK the stack of the calling thread in bytes (default 1 MB; 0 is the runtime's default).
public class BreakItP6DeepTests
{
    private static readonly int Depth = int.Parse(Environment.GetEnvironmentVariable("BI_P6_DEPTH") ?? "20000");

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Due { get; set; }
    }

    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    private static ISpecification<Row> Chain(int count)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id == -1);
        for (int i = 0; i < count; i++)
        {
            int id = i;
            spec = spec.Or(Spec.Where<Row>(r => r.Id == id));
        }

        return spec;
    }

    private static T OnSmallThread<T>(Func<T> call)
    {
        T result = default!;
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { result = call(); }
            catch (Exception e) { failure = e; }
        }, int.Parse(Environment.GetEnvironmentVariable("BI_P6_STACK") ?? "1048576"));
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new InvalidOperationException("failed", failure);
        return result;
    }

    [Fact]
    public void D0_Control_IsSatisfiedBy_Of_A_Deep_Chain_Completes()
    {
        OnSmallThread(() => AnyOf(Depth).IsSatisfiedBy(new Row { Id = 1 })).ShouldBeTrue();
    }

    [Fact]
    public void D1_Compile_Of_A_Deep_Chain_Completes()
    {
        OnSmallThread(() => AnyOf(Depth).Compile()(new Row { Id = 1 })).ShouldBeTrue();
    }

    [Fact]
    public void D2_Timeline_Of_A_Deep_Chain_Completes()
    {
        DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        OnSmallThread(() => AnyOf(Depth).Timeline(new Row { Id = 1 }, from, from.AddDays(1))).IsAlwaysSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void D3_HowToSatisfy_Of_A_Deep_Chain_Completes()
    {
        ISpecification<Row> spec = AnyOf(Depth).And(Spec.Where<Row>(r => r.Due > new DateTime(2026, 1, 1)));
        OnSmallThread(() => spec.HowToSatisfy(new Row { Id = 1 }, o => o.Freeze(r => r.Id))).IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void D4_IsTimeDependent_Of_A_Deep_Chain_Completes()
    {
        OnSmallThread(() => AnyOf(Depth).IsTimeDependent).ShouldBeFalse();
    }

    [Fact]
    public void D5_AsOf_Of_A_Deep_Chain_Completes()
    {
        DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        OnSmallThread(() => AnyOf(Depth).AsOf(from).IsSatisfiedBy(new Row { Id = 1 })).ShouldBeTrue();
    }
}
