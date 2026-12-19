using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 4, area logic-p3-fixes (BI-4.7): a null array on the entity in Timeline / NextChange / HowToSatisfy.
/// Each test states the expected behaviour; a failing test is a defect.
/// </summary>
public class BreakItP4NullArrayEngineTests
{
    private sealed class Order
    {
        public int Id { get; set; }
        public DateTime Created { get; set; }
        public DateTimeOffset At { get; set; }
        public int[]? Codes { get; set; }
    }

    // ---------------------------------------------------------------- a null array on the entity

    private sealed class HasCode(int code) : Specification<Order>
    {
        public override Expression<Func<Order, bool>> ToExpression() => o => o.Codes!.Contains(code);
    }

    private static readonly ISpecification<Order> Recent = Temporal<Order>.For(o => o.Created).WithinLast(TimeSpan.FromDays(7));

    private static Order OrderWith(int[]? codes) => new() { Id = 5, Created = DateTime.UtcNow.AddDays(-1), Codes = codes };

    public static TheoryData<bool> Forms => [true, false];

    private static ISpecification<Order> Has5(bool classBased) =>
        classBased ? new HasCode(5) : Spec.Where<Order>(o => o.Codes!.Contains(5));

    // Control: with an empty array every feature agrees with IsSatisfiedBy.
    [Theory]
    [MemberData(nameof(Forms))]
    public void Control_Timeline_Agrees_With_IsSatisfiedBy_For_An_Empty_Array(bool classBased)
    {
        ISpecification<Order> spec = Has5(classBased).Not().And(Recent);
        Order order = OrderWith([]);
        DateTimeOffset now = DateTimeOffset.UtcNow;

        spec.IsSatisfiedBy(order).ShouldBeTrue();
        spec.Timeline(order, now, now.AddDays(30)).IsSatisfiedAt(now.AddHours(1)).ShouldBeTrue();
        spec.NextChange(order, TimeSpan.FromDays(30)).ShouldNotBeNull();
    }

    // "Has no code 5 and was created in the last 7 days" holds now for an order whose array is null
    // (IsSatisfiedBy says so), and stops holding in six days.
    [Theory]
    [MemberData(nameof(Forms))]
    public void Timeline_Should_Agree_With_IsSatisfiedBy_For_A_Null_Array_On_The_Entity(bool classBased)
    {
        ISpecification<Order> spec = Has5(classBased).Not().And(Recent);
        Order order = OrderWith(null);
        DateTimeOffset now = DateTimeOffset.UtcNow;

        spec.IsSatisfiedBy(order).ShouldBeTrue();

        SpecificationTimeline timeline = spec.Timeline(order, now, now.AddDays(30));

        timeline.IsNeverSatisfied.ShouldBeFalse("the timeline says the order never satisfies what IsSatisfiedBy says it satisfies now");
        timeline.IsSatisfiedAt(now.AddHours(1)).ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(Forms))]
    public void NextChange_Should_Find_The_Change_For_A_Null_Array_On_The_Entity(bool classBased)
    {
        ISpecification<Order> spec = Has5(classBased).Not().And(Recent);
        Order order = OrderWith(null);

        spec.IsSatisfiedBy(order).ShouldBeTrue();

        TimeChange? change = spec.NextChange(order, TimeSpan.FromDays(30));

        change.ShouldNotBeNull("the order leaves the 7-day window in six days");
        change.BecomesSatisfied.ShouldBeFalse();
    }

    // Control: the same question with an empty array is answered with "Id: 5 -> 10".
    [Theory]
    [MemberData(nameof(Forms))]
    public void Control_HowToSatisfy_Finds_The_Change_For_An_Empty_Array(bool classBased)
    {
        ISpecification<Order> spec = Has5(classBased).Not().And(Spec.Where<Order>(o => o.Id > 9));

        spec.HowToSatisfy(OrderWith([])).IsAchievable.ShouldBeTrue();
    }

    // "Has no code 5 and Id > 9": raising Id to 10 satisfies it, and IsSatisfiedBy agrees.
    [Theory]
    [MemberData(nameof(Forms))]
    public void HowToSatisfy_Should_Find_The_Change_For_A_Null_Array_On_The_Entity(bool classBased)
    {
        ISpecification<Order> spec = Has5(classBased).Not().And(Spec.Where<Order>(o => o.Id > 9));

        spec.IsSatisfiedBy(new Order { Id = 10, Codes = null }).ShouldBeTrue();

        CounterfactualResult result = spec.HowToSatisfy(OrderWith(null));

        result.IsAchievable.ShouldBeTrue(result.ToString());
    }
}
