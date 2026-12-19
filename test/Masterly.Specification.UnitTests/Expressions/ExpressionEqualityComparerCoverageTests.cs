using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class ExpressionEqualityComparerCoverageTests
{
    private class Base
    {
        public string Name { get; init; } = "";
    }

    private sealed class Derived : Base;

    private sealed class Box<T>
    {
        public int Count { get; init; }
    }

    private sealed record Owner(string Name);

    private sealed record Pair(int A, int B);

    private sealed class Grid
    {
        public int this[int index] => index;

        public int this[string key] => key.Length;
    }

    private sealed class Item
    {
        public int Age { get; init; }
        public int Other { get; init; }
        public long Big { get; init; }
        public bool Flag { get; init; }
        public string Name { get; init; } = "";
        public object? Tag { get; init; }
        public Owner? Owner { get; init; }
        public List<int> List { get; init; } = [];
        public Box<int> IntBox { get; init; } = new();
        public Box<long> LongBox { get; init; } = new();
        public Func<int, bool> Check { get; init; } = static _ => true;
        public Func<int, bool> Verify { get; init; } = static _ => true;
        public List<int> Others { get; init; } = [];
        public Grid Cells { get; init; } = new();
    }

    private sealed class SwappableIds : Specification<Item>
    {
        private static readonly System.Reflection.MethodInfo Contains =
            typeof(List<int>).GetMethod(nameof(List<int>.Contains))!;

        public List<int> Ids { get; set; } = [];

        // The list is embedded as a constant, so a new list means a new tree that must be compiled again.
        public override Expression<Func<Item, bool>> ToExpression()
        {
            ParameterExpression item = Expression.Parameter(typeof(Item), "i");
            return Expression.Lambda<Func<Item, bool>>(
                Expression.Call(Expression.Constant(Ids), Contains, Expression.Property(item, nameof(Item.Age))), item);
        }
    }

    private static ISpecification<Item> Where(Expression<Func<Item, bool>> expression) => Spec.Where(expression);

    private static bool Same(Expression<Func<Item, bool>> left, Expression<Func<Item, bool>> right) =>
        Where(left).IsStructurallyEqualTo(Where(right));

    [Fact]
    public void Comparison_Should_Treat_A_Member_Reached_Through_A_Derived_Type_As_The_Same_Member()
    {
        ParameterExpression derived = Expression.Parameter(typeof(Derived), "d");
        Expression<Func<Derived, bool>> viaDerived = Expression.Lambda<Func<Derived, bool>>(
            Expression.Equal(Expression.Property(derived, typeof(Derived).GetProperty(nameof(Base.Name))!), Expression.Constant("a")),
            derived);
        Expression<Func<Derived, bool>> viaBase = Expression.Lambda<Func<Derived, bool>>(
            Expression.Equal(Expression.Property(derived, typeof(Base).GetProperty(nameof(Base.Name))!), Expression.Constant("a")),
            derived);

        Spec.Where(viaDerived).IsStructurallyEqualTo(Spec.Where(viaBase)).ShouldBeTrue();
        SpecificationEqualityComparer<Derived>.Instance.GetHashCode(Spec.Where(viaDerived))
            .ShouldBe(SpecificationEqualityComparer<Derived>.Instance.GetHashCode(Spec.Where(viaBase)));
    }

    [Fact]
    public void Comparison_Should_Distinguish_The_Same_Member_Of_Different_Generic_Instantiations()
    {
        Same(i => i.IntBox.Count == 1, i => i.LongBox.Count == 1).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Method_Calls_By_Method_And_Arguments()
    {
        Same(i => i.Name.StartsWith("a"), i => i.Name.StartsWith("a")).ShouldBeTrue();
        Same(i => i.Name.StartsWith("a"), i => i.Name.EndsWith("a")).ShouldBeFalse();
        Same(i => i.Name.StartsWith("a"), i => i.Name.StartsWith("b")).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Conversion_Operators()
    {
        Same(i => (decimal)i.Age == 1m, i => (decimal)i.Age == 1m).ShouldBeTrue();
        Same(i => (decimal)i.Age == 1m, i => (decimal)i.Big == 1m).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Conditional_Expressions()
    {
        Same(i => (i.Flag ? i.Age : i.Other) > 1, i => (i.Flag ? i.Age : i.Other) > 1).ShouldBeTrue();
        Same(i => (i.Flag ? i.Age : i.Other) > 1, i => (i.Flag ? i.Other : i.Age) > 1).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Invocations()
    {
        Same(i => i.Check(i.Age), i => i.Check(i.Age)).ShouldBeTrue();
        Same(i => i.Check(i.Age), i => i.Check(i.Other)).ShouldBeFalse();
        Same(i => i.Check(i.Age), i => i.Verify(i.Age)).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Type_Tests()
    {
        Same(i => i.Tag is string, i => i.Tag is string).ShouldBeTrue();
        Same(i => i.Tag is string, i => i.Tag is int).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Constructor_Calls_And_Array_Literals()
    {
        Same(i => new Pair(i.Age, 1).A > 0, i => new Pair(i.Age, 1).A > 0).ShouldBeTrue();
        Same(i => new Pair(i.Age, 1).A > 0, i => new Pair(i.Age, 2).A > 0).ShouldBeFalse();
        Same(i => new DateTime(i.Age, 1, 1).Year > 0, i => new DateTime(i.Age, 1, 1, 0, 0, 0).Year > 0).ShouldBeFalse();
        Same(i => new[] { i.Age, i.Other }.Contains(5), i => new[] { i.Age, i.Other }.Contains(5)).ShouldBeTrue();
        Same(i => new[] { i.Age, i.Other }.Contains(5), i => new[] { i.Age }.Contains(5)).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Indexers()
    {
        static Expression<Func<Item, bool>> ItemAt(int index)
        {
            ParameterExpression item = Expression.Parameter(typeof(Item), "i");
            IndexExpression element = Expression.Property(Expression.Property(item, nameof(Item.List)), "Item", Expression.Constant(index));
            return Expression.Lambda<Func<Item, bool>>(Expression.GreaterThan(element, Expression.Constant(0)), item);
        }

        static Expression<Func<Item, bool>> Indexed(string collection, Expression index)
        {
            ParameterExpression item = Expression.Parameter(typeof(Item), "i");
            IndexExpression element = Expression.Property(Expression.Property(item, collection), "Item", index);
            return Expression.Lambda<Func<Item, bool>>(Expression.GreaterThan(element, Expression.Constant(0)), item);
        }

        Same(ItemAt(0), ItemAt(0)).ShouldBeTrue();
        Same(ItemAt(0), ItemAt(1)).ShouldBeFalse();
        Same(ItemAt(0), Indexed(nameof(Item.Others), Expression.Constant(0))).ShouldBeFalse();
        Same(Indexed(nameof(Item.Cells), Expression.Constant(1)), Indexed(nameof(Item.Cells), Expression.Constant("a"))).ShouldBeFalse();
        Where(ItemAt(1)).IsSatisfiedBy(new Item { List = [0, 3] }).ShouldBeTrue();
        Where(Indexed(nameof(Item.Cells), Expression.Constant("ab"))).IsSatisfiedBy(new Item()).ShouldBeTrue();
    }

    [Fact]
    public void Comparison_Should_Treat_Default_Values_Of_The_Same_Type_As_Equal()
    {
        static Expression<Func<Item, bool>> AgeIsDefault()
        {
            ParameterExpression item = Expression.Parameter(typeof(Item), "i");
            return Expression.Lambda<Func<Item, bool>>(
                Expression.Equal(Expression.Property(item, nameof(Item.Age)), Expression.Default(typeof(int))), item);
        }

        Same(AgeIsDefault(), AgeIsDefault()).ShouldBeTrue();
        Where(AgeIsDefault()).IsSatisfiedBy(new Item()).ShouldBeTrue();
    }

    [Fact]
    public void Comparison_Should_Treat_Other_Node_Kinds_As_Equal_Only_To_The_Same_Instance()
    {
        Expression<Func<Item, bool>> listInit = i => new List<int> { i.Age }.Count > 0;

        Where(listInit).IsStructurallyEqualTo(Where(listInit)).ShouldBeTrue();
        Same(i => new List<int> { i.Age }.Count > 0, i => new List<int> { i.Age }.Count > 0).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Distinguish_A_Coalesce_With_A_Conversion_From_One_Without()
    {
        static Expression<Func<Item, bool>> NameOrEmpty(bool withConversion)
        {
            ParameterExpression item = Expression.Parameter(typeof(Item), "i");
            Expression<Func<string, string>> trim = static s => s.Trim();
            Expression name = Expression.Property(item, nameof(Item.Name));
            Expression coalesce = withConversion
                ? Expression.Coalesce(name, Expression.Constant(""), trim)
                : Expression.Coalesce(name, Expression.Constant(""));
            return Expression.Lambda<Func<Item, bool>>(Expression.Equal(coalesce, Expression.Constant("a")), item);
        }

        Same(NameOrEmpty(false), NameOrEmpty(false)).ShouldBeTrue();
        Same(NameOrEmpty(true), NameOrEmpty(true)).ShouldBeTrue();
        Same(NameOrEmpty(false), NameOrEmpty(true)).ShouldBeFalse();
        Same(NameOrEmpty(true), NameOrEmpty(false)).ShouldBeFalse();
        Where(NameOrEmpty(true)).IsSatisfiedBy(new Item { Name = " a " }).ShouldBeTrue();
    }

    [Fact]
    public void Comparison_Should_Distinguish_A_Null_Constant_From_A_Value()
    {
        Same(i => i.Name == null, i => i.Name == "a").ShouldBeFalse();
        Same(i => i.Name == "a", i => i.Name == null).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Captured_Arrays_Element_By_Element()
    {
        int[] first = [1, 2];
        int[] same = [1, 2];
        int[] different = [1, 3];
        int[] longer = [1, 2, 3];

        Same(i => first.Contains(i.Age), i => same.Contains(i.Age)).ShouldBeTrue();
        Same(i => first.Contains(i.Age), i => different.Contains(i.Age)).ShouldBeFalse();
        Same(i => first.Contains(i.Age), i => longer.Contains(i.Age)).ShouldBeFalse();
        Same(i => longer.Contains(i.Age), i => first.Contains(i.Age)).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Captured_Lists_Element_By_Element()
    {
        List<int> first = [1, 2];
        List<int> same = [1, 2];
        List<int> different = [2, 1];

        Same(i => first.Contains(i.Age), i => same.Contains(i.Age)).ShouldBeTrue();
        Same(i => first.Contains(i.Age), i => different.Contains(i.Age)).ShouldBeFalse();
    }

    [Fact]
    public void Comparison_Should_Compare_Other_Captured_Objects_With_Equals()
    {
        Owner ann = new("Ann");
        Owner anotherAnn = new("Ann");
        Owner bob = new("Bob");

        Same(i => i.Owner == ann, i => i.Owner == anotherAnn).ShouldBeTrue();
        Same(i => i.Owner == ann, i => i.Owner == bob).ShouldBeFalse();
    }

    [Fact]
    public void Compiled_Predicate_Should_Not_Be_Reused_When_An_Embedded_Collection_Is_Replaced()
    {
        SwappableIds spec = new() { Ids = [1, 2] };
        Item two = new() { Age = 2 };

        spec.IsSatisfiedBy(two).ShouldBeTrue();

        // An equal list in a new instance still needs its own delegate, because a reused delegate
        // would keep reading the old list.
        List<int> old = spec.Ids;
        spec.Ids = [1, 2];
        spec.IsSatisfiedBy(two).ShouldBeTrue();
        old.Remove(2);
        spec.IsSatisfiedBy(two).ShouldBeTrue();

        spec.Ids = [3];
        spec.IsSatisfiedBy(two).ShouldBeFalse();
    }
}
