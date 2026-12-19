using System.Runtime.ExceptionServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// BI-7.31: the expression of a count composite (Exactly, AtLeast, AtMost) nested thousands of levels deep is built,
/// explained and evaluated on a 1 MB stack.
/// </summary>
public class BreakItP7FixCoverageNestedCountTests
{
    private const int OneMegabyte = 1024 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }

        public bool Active { get; set; }
    }

    private static TResult OnAThreadOf<TResult>(int stackSize, Func<TResult> action)
    {
        TResult result = default!;
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = action();
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        }, stackSize);
        thread.Start();
        thread.Join();
        failure?.Throw();
        return result;
    }

    private static ISpecification<Row> Nested(int levels, Func<ISpecification<Row>, ISpecification<Row>, ISpecification<Row>> wrap)
    {
        ISpecification<Row> spec = Spec.Where<Row>(r => r.Id > 0);
        for (int i = 1; i < levels; i++)
            spec = wrap(Spec.Where<Row>(r => r.Active), spec);

        return spec;
    }

    [Fact]
    public void Exactly_Nested_3000_Levels_Should_Be_Explained_And_Evaluated()
    {
        ISpecification<Row> spec = Nested(3000, (leaf, inner) => Specifications.Exactly(1, leaf, inner));
        Row row = new() { Id = 3 };

        OnAThreadOf(OneMegabyte, () => spec.Explain()).ShouldStartWith("0 + IF (Active) THEN 1 ELSE 0 + IF (0 + IF (Active)");
        OnAThreadOf(OneMegabyte, () => spec.Evaluate(row)).IsSatisfied.ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(row)).ShouldBeTrue();
    }

    [Fact]
    public void AtMost_Nested_3000_Levels_Should_Be_Explained_And_Evaluated()
    {
        ISpecification<Row> spec = Nested(3000, (leaf, inner) => Specifications.AtMost(0, leaf, inner));
        Row row = new() { Id = 3 };

        OnAThreadOf(OneMegabyte, () => spec.Explain()).ShouldStartWith("0 + IF (Active) THEN 1 ELSE 0 + IF (0 + IF (Active)");
        bool expected = OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(row));
        OnAThreadOf(OneMegabyte, () => spec.Evaluate(row)).IsSatisfied.ShouldBe(expected);
    }

    // The count composites alternate with a binary operator, whose expression is built by another path.
    [Fact]
    public void AtLeast_Nested_3000_Levels_Through_And_Should_Be_Evaluated()
    {
        ISpecification<Row> spec = Nested(3000, (leaf, inner) => Specifications.AtLeast(1, leaf, Spec.Where<Row>(r => r.Id < 10).And(inner)));
        Row row = new() { Id = 3 };

        OnAThreadOf(OneMegabyte, () => spec.Evaluate(row)).IsSatisfied.ShouldBeTrue();
    }

    // In memory each composite evaluates its children through their own IsSatisfiedBy, one frame per level. The leaf is
    // shared, so that it is compiled once.
    [Fact]
    public void Count_Composites_Nested_20000_Levels_Should_Be_Evaluated_In_Memory()
    {
        ISpecification<Row> active = Spec.Where<Row>(r => r.Active);
        Row row = new() { Id = 3 };

        OnAThreadOf(OneMegabyte, () => Nested(20_000, (_, inner) => Specifications.AtLeast(1, active, inner)).IsSatisfiedBy(row)).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => Nested(20_000, (_, inner) => Specifications.Exactly(1, active, inner)).IsSatisfiedBy(row)).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => Nested(20_000, (_, inner) => Specifications.AtMost(1, active, inner)).IsSatisfiedBy(row)).ShouldBeTrue();
    }
}
