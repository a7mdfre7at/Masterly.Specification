using System.Linq.Expressions;
using System.Reflection;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class CapturedValueInlinerCoverageTests
{
    private const int Threshold = 21;

    private static readonly int Limit = 18;

    // Read by a single test only: the inliner must leave a mutable static field live.
    private static int _mutableLimit = 5;

    private enum Status
    {
        Draft,
        Active,
        Closed
    }

    private enum Color
    {
        Red,
        Green,
        Blue
    }

    private sealed record Pair(int A, int B);

    private sealed class Settings
    {
        public int Minimum { get; init; }
    }

    private sealed class Broken
    {
        public int Value => throw new InvalidOperationException("broken getter");
    }

    private sealed class Item
    {
        public int Age { get; init; }
        public int Code { get; init; }
        public int? Maybe { get; init; }
        public long Big { get; init; }
        public byte Small { get; init; }
        public double Ratio { get; init; }
        public float Single { get; init; }
        public string? Name { get; init; }
        public Status Status { get; init; }
        public Color Color { get; init; }
        public DateTime Created { get; init; }
    }

    private static ISpecification<Item> Where(Expression<Func<Item, bool>> expression) => Spec.Where(expression);

    [Fact]
    public void Inlining_Should_Freeze_Static_Readonly_Fields()
    {
        ISpecification<Item> spec = Where(i => i.Age > Limit);

        spec.Describe().ShouldBe("Age > 18");
        spec.IsStructurallyEqualTo(Where(i => i.Age > 18)).ShouldBeTrue();
    }

    [Fact]
    public void Inlining_Should_Freeze_A_Constant_Field_Read()
    {
        FieldInfo threshold = typeof(CapturedValueInlinerCoverageTests).GetField(nameof(Threshold), BindingFlags.NonPublic | BindingFlags.Static)!;
        ParameterExpression item = Expression.Parameter(typeof(Item), "i");
        Expression<Func<Item, bool>> expression = Expression.Lambda<Func<Item, bool>>(
            Expression.GreaterThan(Expression.Property(item, nameof(Item.Age)), Expression.Field(null, threshold)), item);

        Where(expression).Describe().ShouldBe("Age > 21");
        Where(expression).Simplify().IsStructurallyEqualTo(Where(i => i.Age > 21)).ShouldBeTrue();
    }

    [Fact]
    public void Inlining_Should_Leave_Mutable_Static_Fields_Live()
    {
        ISpecification<Item> simplified = Where(i => i.Age > _mutableLimit).Simplify();

        simplified.Describe().ShouldBe("Age > CapturedValueInlinerCoverageTests._mutableLimit");
        simplified.IsSatisfiedBy(new Item { Age = 6 }).ShouldBeTrue();

        _mutableLimit = 10;
        try
        {
            simplified.IsSatisfiedBy(new Item { Age = 6 }).ShouldBeFalse();
        }
        finally
        {
            _mutableLimit = 5;
        }
    }

    [Fact]
    public void Inlining_Should_Read_Properties_Of_Captured_Objects()
    {
        Settings settings = new() { Minimum = 30 };

        Where(i => i.Age >= settings.Minimum).Describe().ShouldBe("Age >= 30");
        Where(i => i.Age >= settings.Minimum).IsStructurallyEqualTo(Where(i => i.Age >= 30)).ShouldBeTrue();
    }

    [Fact]
    public void Inlining_Should_Leave_A_Throwing_Getter_To_Throw_At_Evaluation()
    {
        Broken broken = new();
        ISpecification<Item> spec = Where(i => i.Age > broken.Value);

        spec.Describe().ShouldBe("Age > Value");
        ISpecification<Item> simplified = spec.Simplify();
        Should.Throw<InvalidOperationException>(() => simplified.IsSatisfiedBy(new Item()));
    }

    [Fact]
    public void Inlining_Should_Not_Fold_Constructors_That_Are_Not_Known_Values()
    {
        Where(i => i.Created > new DateTime()).Describe().ShouldBe("Created > new DateTime()");
        Where(i => new Pair(1, 2).A == i.Age).Describe().ShouldBe("new Pair(1, 2).A == Age");
        Where(i => i.Created > new DateTime(i.Age, 1, 1)).Describe().ShouldBe("Created > new DateTime(Age, 1, 1)");
    }

    [Fact]
    public void Inlining_Should_Fold_A_Known_Value_Constructor()
    {
        Where(i => i.Created > new DateTime(2024, 5, 6)).Describe().ShouldBe("Created > 2024-05-06");
    }

    [Fact]
    public void Inlining_Should_Leave_A_Constructor_With_Invalid_Arguments_To_Throw_At_Evaluation()
    {
        ISpecification<Item> spec = Where(i => i.Created > new DateTime(2024, 13, 1));

        spec.Describe().ShouldBe("Created > new DateTime(2024, 13, 1)");
        ISpecification<Item> simplified = spec.Simplify();
        Should.Throw<ArgumentOutOfRangeException>(() => simplified.IsSatisfiedBy(new Item()));
    }

    [Fact]
    public void Inlining_Should_Convert_A_Null_Constant_To_A_Reference_Or_Nullable_Type()
    {
        object? none = null;

        Where(i => i.Name == (string?)none).Describe().ShouldBe("Name == null");
        Where(i => i.Maybe == (int?)none).Simplify().IsSatisfiedBy(new Item()).ShouldBeTrue();
        Where(i => i.Maybe == (int?)none).Simplify().IsSatisfiedBy(new Item { Maybe = 1 }).ShouldBeFalse();
    }

    [Fact]
    public void Inlining_Should_Keep_The_Unboxing_Of_A_Null_Constant_To_A_Value_Type()
    {
        object? none = null;
        ISpecification<Item> simplified = Where(i => i.Age == (int)none!).Simplify();

        Should.Throw<NullReferenceException>(() => simplified.IsSatisfiedBy(new Item()));
    }

    [Fact]
    public void Inlining_Should_Convert_Integers_To_Enums_And_Back()
    {
        int code = 1;

        Where(i => i.Status == (Status)code).Describe().ShouldBe("Status == Status.Active");
        Where(i => i.Status == (Status)code).IsStructurallyEqualTo(Where(i => i.Status == Status.Active)).ShouldBeTrue();
    }

    [Fact]
    public void Inlining_Should_Widen_Numeric_Constants()
    {
        int five = 5;
        char letter = 'A';
        float half = 0.5f;
        double quarter = 0.25;

        Where(i => i.Big == five).IsStructurallyEqualTo(Where(i => i.Big == 5L)).ShouldBeTrue();
        Where(i => i.Code == letter).IsStructurallyEqualTo(Where(i => i.Code == 65)).ShouldBeTrue();
        Where(i => i.Ratio == half).IsStructurallyEqualTo(Where(i => i.Ratio == 0.5)).ShouldBeTrue();
        Where(i => i.Single == (float)quarter).IsStructurallyEqualTo(Where(i => i.Single == 0.25f)).ShouldBeTrue();
    }

    [Fact]
    public void Inlining_Should_Keep_A_Truncating_Cast_From_A_Fractional_Value()
    {
        double value = 2.7;
        ISpecification<Item> simplified = Where(i => i.Age == (int)value).Simplify();

        simplified.IsSatisfiedBy(new Item { Age = 2 }).ShouldBeTrue();
        simplified.IsSatisfiedBy(new Item { Age = 3 }).ShouldBeFalse();
    }

    [Fact]
    public void Inlining_Should_Keep_A_Cast_That_Overflows()
    {
        int big = 300;
        ISpecification<Item> simplified = Where(i => i.Small == (byte)big).Simplify();

        // An unchecked cast wraps 300 to 44.
        simplified.IsSatisfiedBy(new Item { Small = 44 }).ShouldBeTrue();
        simplified.IsSatisfiedBy(new Item { Small = 255 }).ShouldBeFalse();
    }

    [Fact]
    public void Inlining_Should_Keep_A_Cast_Between_Enum_Types()
    {
        Status status = Status.Closed;
        ISpecification<Item> simplified = Where(i => i.Color == (Color)status).Simplify();

        simplified.IsSatisfiedBy(new Item { Color = Color.Blue }).ShouldBeTrue();
        simplified.IsSatisfiedBy(new Item { Color = Color.Red }).ShouldBeFalse();
    }
}
