using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageSpanProviderFormTests
{
    private sealed class Item
    {
        public int Age { get; init; }
        public string[]? Tags { get; init; }
    }

    [Fact]
    public void ToExpression_Should_Hold_The_Plain_Enumerable_Call()
    {
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Tags!.Contains("vip"));

        MethodCallExpression call = spec.ToExpression().Body.ShouldBeAssignableTo<MethodCallExpression>()!;
        call.Method.DeclaringType.ShouldBe(typeof(Enumerable));
    }

    [Fact]
    public void Composed_And_Cached_Specifications_Should_Treat_A_Null_Array_As_Empty_In_Memory()
    {
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Age > 1).And(Spec.Where<Item>(i => i.Tags!.Contains("vip")));
        Item item = new() { Age = 2 };

        spec.IsSatisfiedBy(item).ShouldBeFalse();
        spec.Cached().IsSatisfiedBy(item).ShouldBeFalse();
        spec.Evaluate(item).IsSatisfied.ShouldBeFalse();
    }

    [Fact]
    public void A_Converted_Null_Array_Should_Be_Guarded_In_Memory()
    {
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression tags = Expression.Convert(Expression.Property(item, nameof(Item.Tags)), typeof(IEnumerable<string>));
        Expression<Func<Item, bool>> lambda = Expression.Lambda<Func<Item, bool>>(
            Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(string)], tags, Expression.Constant("vip")), item);

        Spec.Where(lambda).IsSatisfiedBy(new Item()).ShouldBeFalse();
        Spec.Where(lambda).IsSatisfiedBy(new Item { Tags = ["vip"] }).ShouldBeTrue();
    }
}
