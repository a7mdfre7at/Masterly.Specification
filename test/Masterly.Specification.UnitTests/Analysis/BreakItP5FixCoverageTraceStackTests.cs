using System.Runtime.CompilerServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP5FixCoverageTraceStackTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static SpecificationTrace TraceAtTheStackLimit(ISpecification<Row> spec, Row row)
    {
        if (RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            SpecificationTrace trace = TraceAtTheStackLimit(spec, row);
            GC.KeepAlive(row);
            return trace;
        }

        return spec.Trace(row);
    }

    [Fact]
    public void Trace_Called_With_The_Stack_Already_Low_Should_Complete()
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id > 0).And(Spec.Where<Row>(r => r.Id < 10));
        SpecificationTrace? trace = null;
        Thread thread = new(() => trace = TraceAtTheStackLimit(spec, new Row { Id = 5 }), 256 * 1024);

        thread.Start();
        thread.Join();

        trace.ShouldNotBeNull();
        trace.IsSatisfied.ShouldBeTrue();
        trace.Children.Count.ShouldBe(2);
    }
}
