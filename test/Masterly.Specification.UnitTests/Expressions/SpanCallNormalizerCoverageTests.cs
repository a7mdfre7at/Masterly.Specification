using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SpanCallNormalizerCoverageTests
{
    private sealed class Holder(int[] values)
    {
        public static implicit operator int[](Holder holder) => holder.Values;

        public int[] Values { get; } = values;
    }

    private sealed class Item
    {
        public int Age { get; init; }
        public int Other { get; init; }
        public string Name { get; init; } = "";
        public int[] Numbers { get; init; } = [];
    }

    private static readonly MethodInfo SpanContains = typeof(MemoryExtensions).GetMethods()
        .Single(static m => m.Name == nameof(MemoryExtensions.Contains) && m.IsGenericMethod
            && m.GetParameters() is [{ ParameterType: { IsGenericType: true } first }, _]
            && first.GetGenericTypeDefinition() == typeof(ReadOnlySpan<>))
        .MakeGenericMethod(typeof(int));

    private static MethodCallExpression FindCall(Expression expression, string name)
    {
        CallFinder finder = new(name);
        finder.Visit(expression);
        return finder.Found.ShouldNotBeNull();
    }

    private sealed class CallFinder(string name) : ExpressionVisitor
    {
        public MethodCallExpression? Found { get; private set; }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            if (node.Method.Name == name)
                Found ??= node;

            return base.VisitMethodCall(node);
        }
    }

    [Fact]
    public void Normalization_Should_Rewrite_A_Span_SequenceEqual_Into_The_Enumerable_Form()
    {
        int[] expected = [1, 2];
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Numbers.SequenceEqual(expected));

        FindCall(spec.ToExpression(), nameof(Enumerable.SequenceEqual)).Method.DeclaringType.ShouldBe(typeof(Enumerable));
        spec.IsSatisfiedBy(new Item { Numbers = [1, 2] }).ShouldBeTrue();
        new[] { new Item { Numbers = [1, 2] }, new Item { Numbers = [2, 1] } }.AsQueryable().Where(spec).Count().ShouldBe(1);
    }

    [Fact]
    public void Normalization_Should_Rewrite_A_String_Compared_As_A_Character_Span()
    {
        ISpecification<Item> spec = Spec.Where<Item>(i => i.Name.SequenceEqual("abc"));

        FindCall(spec.ToExpression(), nameof(Enumerable.SequenceEqual)).Method.DeclaringType.ShouldBe(typeof(Enumerable));
        spec.IsSatisfiedBy(new Item { Name = "abc" }).ShouldBeTrue();
        spec.IsSatisfiedBy(new Item { Name = "abd" }).ShouldBeFalse();
    }

    [Fact]
    public void Normalization_Should_Leave_Span_Methods_Without_An_Enumerable_Equivalent()
    {
        int[] ids = [4, 7];

        ISpecification<Item> indexOf = Spec.Where<Item>(i => ids.IndexOf(i.Age) >= 0);
        ISpecification<Item> indexOfAny = Spec.Where<Item>(i => ids.IndexOfAny(i.Age, i.Other) >= 0);
        ISpecification<Item> whiteSpace = Spec.Where<Item>(i => i.Name.IsWhiteSpace());

        FindCall(indexOf.ToExpression(), nameof(MemoryExtensions.IndexOf)).Method.DeclaringType.ShouldBe(typeof(MemoryExtensions));
        FindCall(indexOfAny.ToExpression(), nameof(MemoryExtensions.IndexOfAny)).Method.DeclaringType.ShouldBe(typeof(MemoryExtensions));
        FindCall(whiteSpace.ToExpression(), nameof(MemoryExtensions.IsWhiteSpace)).Method.DeclaringType.ShouldBe(typeof(MemoryExtensions));

        indexOf.Describe().ShouldBe("[4, 7].IndexOf(Age) >= 0");
        indexOfAny.Describe().ShouldBe("[4, 7].IndexOfAny(Age, Other) >= 0");
        whiteSpace.Describe().ShouldBe("Name.AsSpan().IsWhiteSpace()");
    }

    [Fact]
    public void Normalization_Should_Leave_A_Generic_Span_Method_With_Two_Type_Arguments()
    {
        int[] sorted = [1, 3, 5];
        ISpecification<Item> spec = Spec.Where<Item>(i => sorted.BinarySearch(i.Age) >= 0);

        MethodCallExpression call = FindCall(spec.ToExpression(), nameof(MemoryExtensions.BinarySearch));
        call.Method.DeclaringType.ShouldBe(typeof(MemoryExtensions));
        call.Method.GetGenericArguments().Length.ShouldBe(2);
    }

    [Fact]
    public void Normalization_Should_Leave_A_Span_That_Does_Not_Come_From_A_Collection()
    {
        int[] ids = [4, 7];
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression span = Expression.New(typeof(ReadOnlySpan<int>).GetConstructor([typeof(int[])])!, Expression.Constant(ids));
        Expression<Func<Item, bool>> expression = Expression.Lambda<Func<Item, bool>>(
            Expression.Call(SpanContains, span, Expression.Property(item, nameof(Item.Age))), item);

        ISpecification<Item> spec = Spec.Where(expression);

        spec.ToExpression().ShouldBeSameAs(expression);
    }

    [Fact]
    public void Normalization_Should_Leave_A_Span_Converted_From_Another_Span()
    {
        int[] ids = [4, 7];
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression writable = Expression.New(typeof(Span<int>).GetConstructor([typeof(int[])])!, Expression.Constant(ids));
        MethodInfo toReadOnly = typeof(Span<int>).GetMethods()
            .Single(static m => m.Name == "op_Implicit" && m.ReturnType == typeof(ReadOnlySpan<int>));
        Expression<Func<Item, bool>> expression = Expression.Lambda<Func<Item, bool>>(
            Expression.Call(SpanContains, Expression.Call(toReadOnly, writable), Expression.Property(item, nameof(Item.Age))), item);

        ISpecification<Item> spec = Spec.Where(expression);

        spec.ToExpression().ShouldBeSameAs(expression);
    }

    [Fact]
    public void Normalization_Should_Leave_Conversions_That_Do_Not_Produce_A_Span()
    {
        static Expression<Func<Item, bool>> SliceLengthIsOne(Type source, Expression converted)
        {
            MethodInfo asSpan = typeof(MemoryExtensions).GetMethods()
                .Single(m => m.Name == nameof(MemoryExtensions.AsSpan) && m.IsGenericMethod
                    && m.GetParameters() is [{ ParameterType: var first }, { ParameterType: var second }]
                    && second == typeof(int)
                    && (first.IsArray ? source.IsArray : first.IsGenericType && first.GetGenericTypeDefinition() == source))
                .MakeGenericMethod(typeof(int));
            ParameterExpression item = Expression.Parameter(typeof(Item), "i");
            return Expression.Lambda<Func<Item, bool>>(
                Expression.Equal(
                    Expression.Property(Expression.Call(asSpan, converted, Expression.Constant(1)), "Length"),
                    Expression.Constant(1)),
                item);
        }

        int[] values = [4, 7];
        MethodInfo toArray = typeof(Holder).GetMethod("op_Implicit")!;
        MethodInfo toSegment = typeof(ArraySegment<int>).GetMethods()
            .Single(static m => m.Name == "op_Implicit" && m.GetParameters()[0].ParameterType == typeof(int[]));

        Expression<Func<Item, bool>> fromArray = SliceLengthIsOne(typeof(int[]),
            Expression.Call(toArray, Expression.Constant(new Holder(values))));
        Expression<Func<Item, bool>> fromSegment = SliceLengthIsOne(typeof(ArraySegment<>),
            Expression.Call(toSegment, Expression.Constant(values)));

        Spec.Where(fromArray).ToExpression().ShouldBeSameAs(fromArray);
        Spec.Where(fromSegment).ToExpression().ShouldBeSameAs(fromSegment);
    }
}
