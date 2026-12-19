using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class ExpressionFormatterCoverageTests
{
    private enum Status
    {
        Draft,
        Active,
        Closed
    }

    private sealed record Pair(int A, int B);

    private sealed class Owner(string name)
    {
        public override string ToString() => name;
    }

    private sealed class Faceless
    {
        public override string? ToString() => null;
    }

    private readonly record struct Bits(int Value)
    {
        public static Bits operator ~(Bits bits) => new(~bits.Value);

        public static bool operator !(Bits bits) => bits.Value == 0;

        public static bool IsSet(Bits bits) => bits.Value != 0;
    }

    private sealed class Item
    {
        public Bits Mask { get; init; }
        public bool[] Flags { get; init; } = [];
        public int Age { get; init; }
        public int Other { get; init; }
        public int? Maybe { get; init; }
        public bool Flag { get; init; }
        public string Name { get; init; } = "";
        public object? Tag { get; init; }
        public int[] Numbers { get; init; } = [];
        public List<int> List { get; init; } = [];
        public Status Status { get; init; }
        public decimal Money { get; init; }
        public Func<int, bool> Check { get; init; } = static _ => true;
        public DateTime Created { get; init; }
        public DateTimeOffset Stamp { get; init; }
        public DateOnly Day { get; init; }
        public TimeOnly Time { get; init; }
        public object? Thing { get; init; }
    }

    private static string Describe(Expression<Func<Item, bool>> expression) => Spec.Where(expression).Describe();

    [Fact]
    public void Describe_Should_Write_Nested_Lambdas_With_Their_Logical_Operators()
    {
        Describe(i => i.Numbers.Any(n => n > 2 && n < 5)).ShouldBe("Numbers.Any(n => n > 2 && n < 5)");
        Describe(i => i.Numbers.Any(n => n < 0 || n > 9)).ShouldBe("Numbers.Any(n => n < 0 || n > 9)");
    }

    [Fact]
    public void Describe_Should_Parenthesise_A_Logical_Operand_Of_The_Other_Kind()
    {
        Describe(i => i.Numbers.Any(n => n > 2 && (n < 5 || n == 9))).ShouldBe("Numbers.Any(n => n > 2 && (n < 5 || n == 9))");
        Describe(i => i.Numbers.Any(n => n == 0 || (n > 2 && n < 5))).ShouldBe("Numbers.Any(n => n == 0 || (n > 2 && n < 5))");
    }

    [Fact]
    public void Describe_Should_Write_A_Lambda_With_Several_Parameters_In_Parentheses()
    {
        Describe(i => i.Numbers.Where((n, index) => n > index).Any()).ShouldBe("Numbers.Where((n, index) => n > index).Any()");
    }

    [Fact]
    public void Describe_Should_Write_A_Negated_Compound_Condition_Inside_A_Lambda_In_Parentheses()
    {
        Describe(i => i.Numbers.Any(n => !(n > 2))).ShouldBe("Numbers.Any(n => !(n > 2))");
    }

    [Fact]
    public void Describe_Should_Write_A_Value_Conditional_As_A_Ternary()
    {
        Describe(i => (i.Flag ? i.Age : i.Other) > 5).ShouldBe("(Flag ? Age : Other) > 5");
    }

    [Fact]
    public void Describe_Should_Write_Type_Tests_And_Safe_Casts()
    {
        Describe(i => i.Tag is string).ShouldBe("Tag is String");
        Describe(i => (i.Tag as string) != null).ShouldBe("Tag != null");
    }

    [Fact]
    public void Describe_Should_Write_Array_Literals_Constructors_And_Array_Access()
    {
        Describe(i => new[] { i.Age, i.Other }.Contains(5)).ShouldBe("[Age, Other].Contains(5)");
        Describe(i => new Pair(i.Age, 1).A > 0).ShouldBe("new Pair(Age, 1).A > 0");
        Describe(i => i.Numbers.Length > 0).ShouldBe("Numbers.Length > 0");
        Describe(i => i.List[0] > 1).ShouldBe("List[0] > 1");
    }

    [Fact]
    public void Describe_Should_Fall_Back_To_The_Expression_Text_For_Other_Node_Kinds()
    {
        Describe(i => new List<int> { i.Age }.Count > 0).ShouldBe("new List`1() {Void Add(Int32)(i.Age)}.Count > 0");
    }

    [Fact]
    public void Describe_Should_Write_Arithmetic_With_Parenthesised_Operands()
    {
        Describe(i => (i.Age + 1) * 2 - i.Other / 3 % 4 > 0).ShouldBe("(((Age + 1) * 2) - ((Other / 3) % 4)) > 0");
        Describe(i => checked(i.Age + i.Other - 1) * 2 > 0).ShouldBe("(((Age + Other) - 1) * 2) > 0");
        Describe(i => checked(i.Age * 2) > 0).ShouldBe("(Age * 2) > 0");
    }

    [Fact]
    public void Describe_Should_Write_Bitwise_Coalesce_And_Shift_Operators()
    {
        Describe(i => (i.Age & 1) == 0).ShouldBe("(Age & 1) == 0");
        Describe(i => (i.Age | 2) == 3).ShouldBe("(Age | 2) == 3");
        Describe(i => (i.Age ^ 3) == 0).ShouldBe("(Age ^ 3) == 0");
        Describe(i => (i.Maybe ?? 0) > 1).ShouldBe("(Maybe ?? 0) > 1");
        Describe(i => (i.Age << 1) > 2).ShouldBe("(Age LeftShift 1) > 2");
    }

    [Fact]
    public void Describe_Should_Write_Unary_Operators()
    {
        Describe(i => -i.Age < 0).ShouldBe("-Age < 0");
        Describe(i => -(i.Age + 1) < 0).ShouldBe("-(Age + 1) < 0");
    }

    [Fact]
    public void Describe_Should_Write_A_Bitwise_Complement_With_A_Tilde()
    {
        Describe(i => ~i.Age > 0).ShouldBe("~Age > 0");
        Describe(i => ~i.Maybe > 0).ShouldBe("~Maybe > 0");
        Describe(i => ~(i.Age + 1) > 0).ShouldBe("~(Age + 1) > 0");
        Describe(i => Bits.IsSet(~i.Mask)).ShouldBe("Bits.IsSet(~Mask)");
        Describe(i => !i.Mask).ShouldBe("!Mask");
        Spec.Where<Item>(i => ~i.Age > 0).IsSatisfiedBy(new Item { Age = -5 }).ShouldBeTrue();
    }

    [Fact]
    public void Describe_Should_Write_Other_Unary_Operators_By_Their_Node_Type()
    {
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression<Func<Item, bool>> expression = Expression.Lambda<Func<Item, bool>>(
            Expression.GreaterThan(Expression.UnaryPlus(Expression.Property(item, nameof(Item.Age))), Expression.Constant(0)),
            item);

        Describe(expression).ShouldBe("UnaryPlus(Age) > 0");
    }

    [Fact]
    public void Describe_Should_Not_Parenthesise_Array_Access()
    {
        Describe(i => i.Numbers[0] > 1).ShouldBe("Numbers[0] > 1");
        Describe(i => i.Numbers[0].ToString() == "1").ShouldBe("Numbers[0].ToString() == \"1\"");
        Describe(i => i.Numbers.Any(n => !i.Flags[n])).ShouldBe("Numbers.Any(n => !Flags[n])");
    }

    [Fact]
    public void Describe_Should_Write_Static_Members_And_Static_Calls_With_Their_Type()
    {
        Describe(i => i.Created < DateTime.Now).ShouldBe("Created < DateTime.Now");
        Describe(i => Math.Abs(i.Age) > 1).ShouldBe("Math.Abs(Age) > 1");
    }

    [Fact]
    public void Describe_Should_Write_Invocations()
    {
        Func<int, bool> local = static n => n > 1;

        Describe(i => i.Check(i.Age)).ShouldBe("Check(Age)");
        Describe(i => local(i.Age)).ShouldBe("<predicate>(Age)");
    }

    [Fact]
    public void Describe_Should_Parenthesise_A_Compound_Receiver()
    {
        Describe(i => (i.Age + i.Other).ToString() == "3").ShouldBe("(Age + Other).ToString() == \"3\"");
    }

    [Fact]
    public void Describe_Should_Write_An_Enum_Comparison_With_The_Constant_On_The_Left()
    {
        Describe(i => Status.Active == i.Status).ShouldBe("Status.Active == Status");
    }

    [Fact]
    public void Describe_Should_Hide_A_Widening_Conversion_In_A_Comparison()
    {
        Describe(i => i.Age > 3L).ShouldBe("Age > 3");
    }

    [Fact]
    public void Describe_Should_Write_A_Fractional_Value_Compared_With_An_Enum_As_A_Number()
    {
        Describe(i => (double)i.Status > 1.5).ShouldBe("Status > 1.5");
    }

    [Fact]
    public void Describe_Should_Write_An_Enum_Constant_Compared_Without_Integer_Conversion()
    {
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression<Func<Item, bool>> expression = Expression.Lambda<Func<Item, bool>>(
            Expression.Equal(
                Expression.Convert(Expression.Property(item, nameof(Item.Status)), typeof(Status?)),
                Expression.Constant(Status.Closed, typeof(Status?))),
            item);

        Describe(expression).ShouldBe("Status == Status.Closed");
    }

    [Fact]
    public void Describe_Should_Format_Date_And_Time_Values()
    {
        DateTime moment = new(2024, 1, 2, 3, 4, 5);
        DateTimeOffset stamp = new(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(3));
        DateOnly day = new(2024, 1, 2);
        TimeOnly time = new(3, 4, 5);

        Describe(i => i.Created > moment).ShouldBe("Created > 2024-01-02T03:04:05");
        Describe(i => i.Stamp > stamp).ShouldBe("Stamp > 2024-01-02T03:04:05+03:00");
        Describe(i => i.Day > day).ShouldBe("Day > 2024-01-02");
        Describe(i => i.Time > time).ShouldBe("Time > 03:04:05");
    }

    [Fact]
    public void Describe_Should_Format_Types_Delegates_And_Plain_Objects()
    {
        Func<int, bool> positive = static n => n > 0;
        Owner owner = new("Ann");
        Faceless faceless = new();

        Describe(i => i.Name.GetType() == typeof(string)).ShouldBe("Name.GetType() == String");
        Describe(i => i.Numbers.Any(positive)).ShouldBe("Numbers.Any(<delegate>)");
        Describe(i => i.Thing == owner).ShouldBe("Thing == Ann");
        Describe(i => i.Thing == faceless).ShouldBe("Thing == ");
    }

    [Fact]
    public void Describe_Should_Truncate_Long_Sequences()
    {
        int[] many = Enumerable.Range(1, 12).ToArray();
        int[] few = [1, 2];

        Describe(i => many.Contains(i.Age)).ShouldBe("[1, 2, 3, 4, 5, 6, 7, 8, 9, 10, ...].Contains(Age)");
        Describe(i => few.Contains(i.Age)).ShouldBe("[1, 2].Contains(Age)");
    }

    [Fact]
    public void Describe_Should_Write_The_Root_Parameter_By_Name_Or_As_X_When_It_Has_None()
    {
        HashSet<Item> chosen = [];
        MethodInfo contains = typeof(HashSet<Item>).GetMethod(nameof(HashSet<Item>.Contains))!;

        ParameterExpression named = Expression.Parameter(typeof(Item), "item");
        ParameterExpression unnamed = Expression.Parameter(typeof(Item));

        Describe(Expression.Lambda<Func<Item, bool>>(Expression.Call(Expression.Constant(chosen), contains, named), named))
            .ShouldBe("[].Contains(item)");
        Describe(Expression.Lambda<Func<Item, bool>>(Expression.Call(Expression.Constant(chosen), contains, unnamed), unnamed))
            .ShouldBe("[].Contains(x)");
    }

    [Fact]
    public void Describe_Should_Hide_A_Call_To_An_Explicit_Conversion_Operator()
    {
        MethodInfo toInt = typeof(decimal).GetMethods()
            .Single(static m => m.Name == "op_Explicit" && m.ReturnType == typeof(int));
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression<Func<Item, bool>> expression = Expression.Lambda<Func<Item, bool>>(
            Expression.GreaterThan(Expression.Call(toInt, Expression.Property(item, nameof(Item.Money))), Expression.Constant(1)),
            item);

        Describe(expression).ShouldBe("Money > 1");
        Spec.Where(expression).IsSatisfiedBy(new Item { Money = 2.5m }).ShouldBeTrue();
    }

    [Fact]
    public void Describe_Should_Parenthesise_An_Invoked_Lambda()
    {
        Expression<Func<int, bool>> big = n => n > 1;
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression<Func<Item, bool>> expression = Expression.Lambda<Func<Item, bool>>(
            Expression.Invoke(big, Expression.Property(item, nameof(Item.Age))), item);

        Describe(expression).ShouldBe("(n => n > 1)(Age)");
        Spec.Where(expression).IsSatisfiedBy(new Item { Age = 2 }).ShouldBeTrue();
    }
}
