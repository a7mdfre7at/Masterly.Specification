using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 3, logic-p2-fixes: probes of deep expressions. Each probe is run on its own, because a
/// stack overflow kills the test host. The depth comes from the BI_P3_DEPTH environment variable; without
/// it every probe returns at once, so that running the whole project does not lose the host.
/// </summary>
public class BreakItP3DeepProbeTests
{
    private static int Depth => int.Parse(Environment.GetEnvironmentVariable("BI_P3_DEPTH") ?? "5000");

    private static bool Disabled => Environment.GetEnvironmentVariable("BI_P3_DEPTH") is null;

    private sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class ChainSpecification(int depth) : Specification<Row>
    {
        private Expression<Func<Row, bool>>? _built;

        public override Expression<Func<Row, bool>> ToExpression()
        {
            if (_built is not null)
                return _built;

            ParameterExpression row = Expression.Parameter(typeof(Row), "r");
            Expression id = Expression.Property(row, nameof(Row.Id));
            Expression body = Expression.Equal(id, Expression.Constant(0));
            for (int i = 1; i < depth; i++)
                body = Expression.OrElse(body, Expression.Equal(id, Expression.Constant(i)));

            return _built = Expression.Lambda<Func<Row, bool>>(body, row);
        }
    }

    private static ISpecification<Row> AnyOf(int count) =>
        Specifications.AnyOf(Enumerable.Range(0, count).Select(id => Spec.Where<Row>(r => r.Id == id)).ToList());

    private static void Log(string step) =>
        File.AppendAllLines(Path.Combine(Path.GetTempPath(), "bi-p3-logic-p2-fixes-a-deep.log"), [DateTime.Now.ToString("O") + " depth " + Depth + " " + step]);

    [Fact]
    public void IsSatisfiedBy_Twice()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = AnyOf(Depth);
        Log("IsSatisfiedBy start");
        spec.IsSatisfiedBy(new Row { Id = Depth - 1 }).ShouldBeTrue();
        Log("IsSatisfiedBy 1 done");
        spec.IsSatisfiedBy(new Row { Id = -1 }).ShouldBeFalse();
        Log("IsSatisfiedBy 2 done");
    }

    [Fact]
    public void Evaluate()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = AnyOf(Depth);
        Log("Evaluate start");
        spec.Evaluate(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Evaluate done");
    }

    [Fact]
    public void Structural_Equality()
    {
        if (Disabled)
            return;

        ISpecification<Row> a = AnyOf(Depth);
        ISpecification<Row> b = AnyOf(Depth);
        Log("IsStructurallyEqualTo start");
        a.IsStructurallyEqualTo(b).ShouldBeTrue();
        Log("IsStructurallyEqualTo done");
    }

    [Fact]
    public void Hash_Code()
    {
        if (Disabled)
            return;

        ISpecification<Row> a = AnyOf(Depth);
        ISpecification<Row> b = AnyOf(Depth);
        Log("GetHashCode start");
        SpecificationEqualityComparer<Row>.Instance.GetHashCode(a)
            .ShouldBe(SpecificationEqualityComparer<Row>.Instance.GetHashCode(b));
        Log("GetHashCode done");
    }

    [Fact]
    public void Dictionary_Key()
    {
        if (Disabled)
            return;

        Dictionary<ISpecification<Row>, string> cache = new(SpecificationEqualityComparer<Row>.Instance);
        Log("Dictionary start");
        cache[AnyOf(Depth)] = "cached";
        cache.ContainsKey(AnyOf(Depth)).ShouldBeTrue();
        Log("Dictionary done");
    }

    [Fact]
    public void Cached_Trace()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = AnyOf(Depth).Cached();
        Log("Cached trace start");
        spec.Trace(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Cached trace done");
    }

    [Fact]
    public void Trace()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = AnyOf(Depth);
        Log("Trace start");
        spec.Trace(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Trace done");
    }

    [Fact]
    public void Chain_Trace()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = new ChainSpecification(Depth);
        Log("Chain trace start");
        spec.Trace(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Chain trace done");
    }

    [Fact]
    public void Chain_Evaluate()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = new ChainSpecification(Depth);
        Log("Chain evaluate start");
        spec.Evaluate(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Chain evaluate done");
    }

    [Fact]
    public void Chain_IsSatisfiedBy_Twice()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = new ChainSpecification(Depth);
        Log("Chain IsSatisfiedBy start");
        spec.IsSatisfiedBy(new Row { Id = Depth - 1 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Row { Id = -1 }).ShouldBeFalse();
        Log("Chain IsSatisfiedBy done");
    }

    [Fact]
    public void Chain_Simplify()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = new ChainSpecification(Depth);
        Log("Chain simplify start");
        spec.Simplify().IsSatisfiedBy(new Row { Id = Depth - 1 }).ShouldBeTrue();
        Log("Chain simplify done");
    }

    [Fact]
    public void Chain_Explain()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = new ChainSpecification(Depth);
        Log("Chain explain start");
        spec.Explain().Length.ShouldBeGreaterThan(Depth);
        Log("Chain explain done");
    }

    [Fact]
    public void Or_Chain_IsSatisfiedBy_Twice()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id == 0);
        for (int i = 1; i < Depth; i++)
        {
            int id = i;
            spec = spec.Or(Spec.Where<Row>(r => r.Id == id));
        }

        Log("Or chain IsSatisfiedBy start");
        spec.IsSatisfiedBy(new Row { Id = Depth - 1 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Row { Id = -1 }).ShouldBeFalse();
        Log("Or chain IsSatisfiedBy done");
    }

    private static ISpecification<Row> OrChain(int count)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id == 0);
        for (int i = 1; i < count; i++)
        {
            int id = i;
            spec = spec.Or(Spec.Where<Row>(r => r.Id == id));
        }

        return spec;
    }

    [Fact]
    public void Or_Chain_Trace()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = OrChain(Depth);
        Log("Or chain trace start");
        spec.Trace(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Or chain trace done");
    }

    [Fact]
    public void Or_Chain_Cached_Trace()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = OrChain(Depth).Cached();
        Log("Or chain cached trace start");
        spec.Trace(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Or chain cached trace done");
    }

    [Fact]
    public void Or_Chain_Evaluate()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = OrChain(Depth);
        Log("Or chain evaluate start");
        spec.Evaluate(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
        Log("Or chain evaluate done");
    }

    [Fact]
    public void Or_Chain_Structural_Equality()
    {
        if (Disabled)
            return;

        ISpecification<Row> a = OrChain(Depth);
        ISpecification<Row> b = OrChain(Depth);
        Log("Or chain equality start");
        a.IsStructurallyEqualTo(b).ShouldBeTrue();
        Log("Or chain equality done");
    }

    [Fact]
    public void Or_Chain_Describe()
    {
        if (Disabled)
            return;

        ISpecification<Row> spec = OrChain(Depth);
        Log("Or chain describe start");
        spec.Describe().Length.ShouldBeGreaterThan(Depth);
        Log("Or chain describe done");
    }

    [Fact]
    public void And_Chain_By_Operator_Trace()
    {
        if (Disabled)
            return;

        Specification<Row> spec = (Specification<Row>)Spec.Where<Row>(r => r.Id != -1);
        for (int i = 2; i <= Depth; i++)
        {
            int id = -i;
            spec &= (Specification<Row>)Spec.Where<Row>(r => r.Id != id);
        }

        Log("And chain trace start");
        spec.IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue();
        Log("And chain IsSatisfiedBy twice done");
        spec.Trace(new Row { Id = 1 }).IsSatisfied.ShouldBeTrue();
        Log("And chain trace done");
    }
}
