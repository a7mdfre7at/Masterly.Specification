using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it follow-up FW1 (BI-6.5 remainder): one comparison whose operand is 20,000 levels deep,
// r.Id == 0 + 0 + ... + 0, through the what-if and time-travel methods, called from a 1 MB thread.
// Before the fix, the what-if methods ended the test process with a stack overflow (from about 15,000
// levels in a Debug build); time travel already passed.
public class BreakItFollowupWhatIfDeepOperandTests
{
    private const int Depth = 20_000;

    private sealed class Row
    {
        public int Id { get; set; }
        public DateTime Due { get; set; }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static Expression DeepZero()
    {
        Expression sum = Expression.Constant(0);
        for (int i = 0; i < Depth; i++)
            sum = Expression.Add(sum, Expression.Constant(0));
        return sum;
    }

    private static ISpecification<Row> DeepId()
    {
        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        return Spec.Where(Expression.Lambda<Func<Row, bool>>(
            Expression.Equal(Expression.Property(r, nameof(Row.Id)), DeepZero()), r));
    }

    private static ISpecification<Row> DeepIdDueLater() =>
        DeepId().And(Spec.Where<Row>(r => r.Due > DateTime.UtcNow));

    private static TResult OnSmallThread<TResult>(Func<TResult> call)
    {
        TResult result = default!;
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { result = call(); }
            catch (Exception e) { failure = e; }
        }, 1024 * 1024);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new InvalidOperationException("failed", failure);
        return result;
    }

    [Fact]
    public void HowToSatisfy_Of_A_Deep_Operand_Should_Suggest_The_Value()
    {
        CounterfactualResult result = OnSmallThread(() => DeepId().HowToSatisfy(new Row { Id = 5 }));

        result.IsAchievable.ShouldBeTrue();
        result.Alternatives[0].Changes.ShouldHaveSingleItem().Member.ShouldBe(nameof(Row.Id));
    }

    [Fact]
    public void HowToViolate_Of_A_Deep_Operand_Should_Suggest_A_Change()
    {
        OnSmallThread(() => DeepId().HowToViolate(new Row { Id = 0 })).IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void NearMisses_Of_A_Deep_Operand_Should_Find_The_Row()
    {
        OnSmallThread(() => new[] { new Row { Id = 5 } }.NearMisses(DeepId()).ToList()).ShouldHaveSingleItem();
    }

    [Fact]
    public void HowToComply_Of_A_Deep_Operand_Should_Suggest_The_Value()
    {
        Policy<Row> policy = Policy.For<Row>().Require(DeepId(), "Id must be zero");
        OnSmallThread(() => policy.HowToComply(new Row { Id = 5 })).IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void Timeline_Of_A_Deep_Operand_Should_Find_The_Change()
    {
        DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Row row = new() { Id = 0, Due = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };

        SpecificationTimeline timeline = OnSmallThread(() => DeepIdDueLater().Timeline(row, from, from.AddDays(1)));

        timeline.Changes.ShouldHaveSingleItem().At.ShouldBe(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void NextChange_Of_A_Deep_Operand_Should_Find_The_Change()
    {
        DateTimeOffset from = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        Row row = new() { Id = 0, Due = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };

        OnSmallThread(() => DeepIdDueLater().NextChange(row, TimeSpan.FromDays(1), new FixedTime(from)))!.At
            .ShouldBe(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void IsTimeDependent_Of_A_Deep_Operand_Should_Be_Read()
    {
        OnSmallThread(() => DeepIdDueLater().IsTimeDependent).ShouldBeTrue();
    }

    [Fact]
    public void AsOf_Of_A_Deep_Operand_Should_Evaluate()
    {
        Row row = new() { Id = 0, Due = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc) };

        OnSmallThread(() => DeepIdDueLater().AsOf(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)).IsSatisfiedBy(row)).ShouldBeTrue();
    }
}
