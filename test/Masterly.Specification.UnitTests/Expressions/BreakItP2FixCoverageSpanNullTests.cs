using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageSpanNullTests
{
    private sealed class Item
    {
        public int Age { get; init; }
        public string[]? Tags { get; init; }
        public string[]? Others { get; init; }
    }

    private static readonly int[] StaticIds = [4, 7];

    private static MethodInfo SpanMethod(string name) => typeof(MemoryExtensions).GetMethods()
        .Single(m => m.Name == name && m.IsGenericMethod
            && m.GetParameters() is [{ ParameterType: { IsGenericType: true } first }, _]
            && first.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>))
        .MakeGenericMethod(typeof(int));

    private static Expression ToSpan(Expression operand) =>
        Expression.Call(typeof(ReadOnlySpan<int>).GetMethod("op_Implicit", [operand.Type])!, operand);

    [Fact]
    public void Normalization_Should_Compare_A_Null_Array_As_Empty_In_SequenceEqual()
    {
        Expression<Func<Item, bool>> lambda = i => i.Tags!.SequenceEqual(i.Others!);
        ISpecification<Item> spec = Spec.Where(lambda);

        lambda.Compile()(new Item()).ShouldBeTrue();
        spec.IsSatisfiedBy(new Item()).ShouldBeTrue();
        spec.IsSatisfiedBy(new Item { Others = [] }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Item { Tags = ["a"] }).ShouldBeFalse();
    }

    [Fact]
    public void Normalization_Should_Leave_A_Constant_Source_Unguarded()
    {
        int[] ids = [4, 7];
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression age = Expression.Property(item, nameof(Item.Age));

        ISpecification<Item> contains = Spec.Where(Expression.Lambda<Func<Item, bool>>(
            Expression.Call(SpanMethod(nameof(MemoryExtensions.Contains)), ToSpan(Expression.Constant(ids)), age), item));
        ISpecification<Item> sequenceEqual = Spec.Where(Expression.Lambda<Func<Item, bool>>(
            Expression.Call(SpanMethod(nameof(MemoryExtensions.SequenceEqual)), ToSpan(Expression.Constant(ids)), ToSpan(Expression.Constant(ids))), item));

        contains.ToExpression().Body.ShouldBeAssignableTo<MethodCallExpression>()!.Arguments[0].ShouldBeOfType<ConstantExpression>();
        sequenceEqual.ToExpression().Body.ShouldBeAssignableTo<MethodCallExpression>()!.Arguments.Take(2).ShouldAllBe(a => a.NodeType == ExpressionType.Constant);
        contains.IsSatisfiedBy(new Item { Age = 7 }).ShouldBeTrue();
        sequenceEqual.IsSatisfiedBy(new Item()).ShouldBeTrue();
    }

    [Fact]
    public void Normalization_Should_Leave_A_Static_Source_Unguarded()
    {
        ISpecification<Item> spec = Spec.Where<Item>(i => StaticIds.Contains(i.Age));

        spec.ToExpression().Body.ShouldBeAssignableTo<MethodCallExpression>()!.Method.DeclaringType.ShouldBe(typeof(Enumerable));
        spec.IsSatisfiedBy(new Item { Age = 4 }).ShouldBeTrue();
    }
}
