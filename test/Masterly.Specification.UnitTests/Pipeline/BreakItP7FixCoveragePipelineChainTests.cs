using System.Linq.Expressions;
using System.Runtime.ExceptionServices;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// BI-7.30: When(...).Otherwise(...), OnlyWhen / SkipWhen and AndThen / OrElse follow a chain of their own kind in a loop,
/// so a chain of any length is evaluated, and its expression built, without running out of a 1 MB stack.
/// </summary>
public class BreakItP7FixCoveragePipelineChainTests
{
    private const int OneMegabyte = 1024 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }

        public bool Active { get; set; }
    }

    // A subclass with an expression of its own: a ladder must not read through it.
    private sealed class AlwaysFalseConditional(ISpecification<Row> whenTrue)
        : ConditionalSpecification<Row>(_ => true, whenTrue)
    {
        public override Expression<Func<Row, bool>> ToExpression() => _ => false;
    }

    // One that writes both members, and evaluates in memory as its base class does.
    private sealed class FalseInQueriesConditional(ISpecification<Row> whenTrue)
        : ConditionalSpecification<Row>(_ => true, whenTrue)
    {
        public override bool IsSatisfiedBy(Row obj) => base.IsSatisfiedBy(obj);

        public override Expression<Func<Row, bool>> ToExpression() => _ => false;
    }

    private static readonly ISpecification<Row> Positive = Spec.Where<Row>(r => r.Id > 0);
    private static readonly ISpecification<Row> Active = Spec.Where<Row>(r => r.Active);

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

    // When(Id != i, When(Id != i - 1, ...).Otherwise(Active)).Otherwise(Active): the ladder nests in the true branch.
    private static ISpecification<Row> TrueBranchLadder(int rungs)
    {
        ISpecification<Row> spec = Positive;
        for (int i = 1; i < rungs; i++)
        {
            int id = i;
            spec = PipelineExtensions.When<Row>(r => r.Id != id, spec).Otherwise(Active);
        }

        return spec;
    }

    private static ISpecification<Row> ElseIfLadder(int rungs)
    {
        ISpecification<Row> spec = Positive;
        for (int i = 1; i < rungs; i++)
        {
            int id = i;
            spec = PipelineExtensions.When<Row>(r => r.Id == id, Active).Otherwise(spec);
        }

        return spec;
    }

    [Fact]
    public void A_Ladder_Nested_In_The_True_Branch_Should_Be_Described_On_A_Small_Stack()
    {
        ISpecification<Row> spec = TrueBranchLadder(4000);

        OnAThreadOf(OneMegabyte, () => spec.Describe()).ShouldNotBeEmpty();
        OnAThreadOf(OneMegabyte, () => spec.Explain()).ShouldNotBeEmpty();
    }

    [Fact]
    public void A_Long_Else_If_Ladder_Should_Be_Evaluated_On_A_Small_Stack()
    {
        ISpecification<Row> spec = ElseIfLadder(100_000);

        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 7, Active = true })).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 7, Active = false })).ShouldBeFalse();
        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 200_000 })).ShouldBeTrue();
    }

    [Fact]
    public void A_Ladder_Expression_Should_Agree_With_Its_Evaluation()
    {
        ISpecification<Row> ladder = ElseIfLadder(5);
        ISpecification<Row> spec = PipelineExtensions.When<Row>(r => r.Active, TrueBranchLadder(4)).Otherwise(ladder);
        Row[] rows = [.. Enumerable.Range(-1, 7).SelectMany(id => new[] { new Row { Id = id }, new Row { Id = id, Active = true } })];

        Func<Row, bool> compiled = spec.ToExpression().Compile();
        foreach (Row row in rows)
            compiled(row).ShouldBe(spec.IsSatisfiedBy(row), $"Id = {row.Id}, Active = {row.Active}");
    }

    [Fact]
    public void A_Conditional_Shared_By_Both_Branches_Should_Be_Built_Once_And_Used_In_Both()
    {
        ISpecification<Row> shared = PipelineExtensions.When<Row>(r => r.Id == 1, Active).Otherwise(Positive);
        ISpecification<Row> spec = PipelineExtensions.When<Row>(r => r.Active, shared).Otherwise(shared);

        ConditionalExpression body = (ConditionalExpression)spec.ToExpression().Body;

        body.IfFalse.ShouldBeSameAs(body.IfTrue);
        spec.ToExpression().Compile()(new Row { Id = 1 }).ShouldBeFalse();
        spec.ToExpression().Compile()(new Row { Id = 2 }).ShouldBeTrue();
    }

    [Fact]
    public void A_Subclass_In_A_Ladder_Should_Keep_Its_Own_Expression_And_Evaluation()
    {
        ISpecification<Row> spec = PipelineExtensions.When<Row>(r => r.Id == 1, Active).Otherwise(new AlwaysFalseConditional(Positive));

        spec.ToExpression().Compile()(new Row { Id = 2 }).ShouldBeFalse();
        // Reading through the subclass would give Positive, which holds for 2.
        spec.IsSatisfiedBy(new Row { Id = 2 }).ShouldBeFalse();
    }

    [Fact]
    public void A_Subclass_In_A_Ladder_That_Writes_Both_Members_Should_Keep_Each_Of_Them()
    {
        ISpecification<Row> spec = PipelineExtensions.When<Row>(r => r.Id == 1, Active).Otherwise(new FalseInQueriesConditional(Positive));

        spec.ToExpression().Compile()(new Row { Id = 2 }).ShouldBeFalse();
        spec.IsSatisfiedBy(new Row { Id = 2 }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Row { Id = -2 }).ShouldBeFalse();
    }

    [Fact]
    public void A_Long_OnlyWhen_Chain_Should_Be_Described_And_Evaluated_On_A_Small_Stack()
    {
        ISpecification<Row> applied = Positive;
        for (int i = 0; i < 100_000; i++)
            applied = i % 2 == 0 ? applied.OnlyWhen(() => true) : applied.SkipWhen(() => false);

        ISpecification<Row> skipped = applied.SkipWhen(() => true);
        for (int i = 0; i < 100_000; i++)
            skipped = skipped.OnlyWhen(() => true);

        OnAThreadOf(OneMegabyte, () => applied.Describe()).ShouldNotBeEmpty();
        OnAThreadOf(OneMegabyte, () => applied.IsSatisfiedBy(new Row { Id = -1 })).ShouldBeFalse();
        OnAThreadOf(OneMegabyte, () => applied.ToExpression().Compile()(new Row { Id = -1 })).ShouldBeFalse();
        OnAThreadOf(OneMegabyte, () => skipped.IsSatisfiedBy(new Row { Id = -1 })).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => skipped.ToExpression().Compile()(new Row { Id = -1 })).ShouldBeTrue();
    }

    [Fact]
    public void A_Long_AndThen_OrElse_Chain_Should_Be_Described_And_Evaluated_On_A_Small_Stack()
    {
        ISpecification<Row> notOne = Spec.Where<Row>(r => r.Id != 1);
        ISpecification<Row> isTwo = Spec.Where<Row>(r => r.Id == 2);
        ISpecification<Row> spec = Positive;
        for (int i = 0; i < 20_000; i++)
            spec = i % 2 == 0 ? spec.AndThen(() => notOne) : spec.OrElse(() => isTwo);

        OnAThreadOf(OneMegabyte, () => spec.Describe()).ShouldNotBeEmpty();
        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 3 })).ShouldBeTrue();
        OnAThreadOf(OneMegabyte, () => spec.IsSatisfiedBy(new Row { Id = 1 })).ShouldBeFalse();
    }

    [Fact]
    public void An_AndThen_OrElse_Chain_Should_Call_Its_Factories_In_Order_And_Short_Circuit()
    {
        List<string> calls = [];
        ISpecification<Row> spec = Positive
            .AndThen(() => { calls.Add("and"); return Active; })
            .OrElse(() => { calls.Add("or"); return Spec.Where<Row>(r => r.Id == -5); });

        spec.IsSatisfiedBy(new Row { Id = 1, Active = true }).ShouldBeTrue();
        calls.ShouldBe(["and"]);

        calls.Clear();
        spec.IsSatisfiedBy(new Row { Id = -5 }).ShouldBeTrue();
        calls.ShouldBe(["or"]);

        calls.Clear();
        Func<Row, bool> compiled = spec.ToExpression().Compile();
        calls.ShouldBe(["and", "or"]);
        compiled(new Row { Id = 1 }).ShouldBeFalse();
        compiled(new Row { Id = -5 }).ShouldBeTrue();
    }
}
