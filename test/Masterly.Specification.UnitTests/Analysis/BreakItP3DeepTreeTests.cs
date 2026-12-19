using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 3, BI-3.5: the tree-based features must survive a long chain built one operand at a time.
/// A stack overflow kills the test host, so this class is the red state when run on its own.
/// </summary>
public class BreakItP3DeepTreeTests
{
    private const int Operands = 2000;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private static ISpecification<Row> OrChain()
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id == 0);
        for (int i = 1; i < Operands; i++)
        {
            int id = i;
            spec = spec.Or(Spec.Where<Row>(r => r.Id == id));
        }

        return spec;
    }

    private static Specification<Row> AndChainByOperator()
    {
        Specification<Row> spec = (Specification<Row>)Spec.Where<Row>(r => r.Id != -1);
        for (int i = 2; i <= Operands; i++)
        {
            int id = -i;
            spec &= (Specification<Row>)Spec.Where<Row>(r => r.Id != id);
        }

        return spec;
    }

    [Fact]
    public void Or_Chain_Trace_Should_Not_Overflow_The_Stack()
    {
        SpecificationTrace trace = OrChain().Trace(new Row { Id = Operands - 1 });

        trace.IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Or_Chain_Describe_Should_Not_Overflow_The_Stack()
    {
        string description = OrChain().Describe();

        description.Split(" OR ").Length.ShouldBe(Operands);
    }

    [Fact]
    public void And_Chain_By_Operator_Trace_Should_Not_Overflow_The_Stack()
    {
        SpecificationTrace trace = AndChainByOperator().Trace(new Row { Id = 1 });

        trace.IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void And_Chain_By_Operator_Describe_Should_Not_Overflow_The_Stack()
    {
        string description = AndChainByOperator().Describe();

        description.Split(" AND ").Length.ShouldBe(Operands);
    }
}
