using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class ExpressionSimplifierCoverageTests
{
    private sealed class Item
    {
        public int Age { get; init; }
        public int Other { get; init; }
        public bool Flag { get; init; }
        public bool Second { get; init; }
        public bool? Maybe { get; init; }
        public string Name { get; init; } = "";
    }

    private static ISpecification<Item> Where(Expression<Func<Item, bool>> expression) => Spec.Where(expression);

    private static readonly Item[] Samples =
    [
        new() { Age = 10, Other = 1, Flag = true, Second = true, Maybe = true },
        new() { Age = 10, Other = 3, Flag = false, Second = true, Maybe = false },
        new() { Age = 0, Other = 3, Flag = true, Second = false },
        new() { Age = 0, Other = 1, Flag = false, Second = false, Maybe = true }
    ];

    private static void ShouldSimplifyTo(ISpecification<Item> spec, string expected)
    {
        ISpecification<Item> simplified = spec.Simplify();

        simplified.Describe().ShouldBe(expected);
        foreach (Item sample in Samples)
            simplified.IsSatisfiedBy(sample).ShouldBe(spec.IsSatisfiedBy(sample));
    }

    [Fact]
    public void Simplify_Should_Pick_The_Branch_Of_A_Conditional_With_A_Known_Test()
    {
        bool yes = true;
        bool no = false;

        ShouldSimplifyTo(Where(i => yes ? i.Age > 5 : i.Other > 2), "Age > 5");
        ShouldSimplifyTo(Where(i => no ? i.Age > 5 : i.Other > 2), "Other > 2");
    }

    [Fact]
    public void Simplify_Should_Drop_A_Conditional_Whose_Branches_Are_The_Same()
    {
        ShouldSimplifyTo(Where(i => i.Flag ? i.Age > 5 : i.Age > 5), "Age > 5");
    }

    [Fact]
    public void Simplify_Should_Turn_A_Conditional_With_A_Constant_Branch_Into_A_Junction()
    {
        ShouldSimplifyTo(Where(i => i.Flag ? true : i.Age > 5), "Flag OR Age > 5");
        ShouldSimplifyTo(Where(i => i.Flag ? false : i.Age > 5), "NOT Flag AND Age > 5");
        ShouldSimplifyTo(Where(i => i.Flag ? i.Age > 5 : true), "NOT Flag OR Age > 5");
        ShouldSimplifyTo(Where(i => i.Flag ? i.Age > 5 : false), "Flag AND Age > 5");
    }

    [Fact]
    public void Simplify_Should_Keep_A_Conditional_That_Cannot_Be_Reduced()
    {
        ShouldSimplifyTo(Where(i => i.Flag ? i.Age > 5 : i.Other > 2), "IF Flag THEN Age > 5 ELSE Other > 2");
    }

    [Fact]
    public void Simplify_Should_Remove_Comparisons_With_Boolean_Constants()
    {
        ShouldSimplifyTo(Where(i => i.Flag == true), "Flag");
        ShouldSimplifyTo(Where(i => i.Flag == false), "NOT Flag");
        ShouldSimplifyTo(Where(i => i.Flag != true), "NOT Flag");
        ShouldSimplifyTo(Where(i => i.Flag != false), "Flag");
        ShouldSimplifyTo(Where(i => true == i.Flag), "Flag");
        ShouldSimplifyTo(Where(i => false == i.Flag), "NOT Flag");
    }

    [Fact]
    public void Simplify_Should_Keep_Comparisons_Between_Two_Boolean_Conditions()
    {
        ShouldSimplifyTo(Where(i => i.Flag == i.Second), "Flag == Second");
        ShouldSimplifyTo(Where(i => i.Flag != i.Second), "Flag != Second");
        ShouldSimplifyTo(Where(i => (i.Flag == true) == (i.Second != false)), "Flag == Second");
    }

    [Fact]
    public void Simplify_Should_Leave_Nullable_Boolean_Comparisons_Alone()
    {
        ShouldSimplifyTo(Where(i => i.Maybe == true), "Maybe == true");
    }

    [Fact]
    public void Simplify_Should_Reduce_A_Junction_Of_Only_Neutral_Constants()
    {
        ShouldSimplifyTo(Spec.Any<Item>().And(Spec.Any<Item>()), "true");
        ShouldSimplifyTo(Spec.None<Item>().Or(Spec.None<Item>()), "false");
    }

    [Fact]
    public void Simplify_Should_Negate_A_Condition_That_Folded_To_A_Constant()
    {
        ShouldSimplifyTo(Where(i => i.Age > 1).And(Spec.None<Item>()).Not(), "true");
        ShouldSimplifyTo(Where(i => i.Age > 1).Or(Spec.Any<Item>()).Not(), "false");
    }

    [Fact]
    public void Simplify_Should_Invert_An_Inequality_Into_An_Equality()
    {
        ShouldSimplifyTo(Where(i => i.Name != "a").Not(), "Name == \"a\"");
        ShouldSimplifyTo(Where(i => i.Age != 3).Not(), "Age == 3");
    }

    [Fact]
    public void Simplify_Should_Keep_The_Negation_Of_A_Non_Comparison()
    {
        ShouldSimplifyTo(Where(i => i.Flag & i.Second).Not(), "NOT Flag & Second");
    }
}
