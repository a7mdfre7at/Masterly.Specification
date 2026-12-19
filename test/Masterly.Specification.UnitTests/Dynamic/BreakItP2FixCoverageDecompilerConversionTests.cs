using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageDecompilerConversionTests
{
    public enum Level
    {
        None = 0,
        Low = 1
    }

    public sealed class Numbers
    {
        public sbyte S8 { get; init; }
        public byte U8 { get; init; }
        public short I16 { get; init; }
        public ushort U16 { get; init; }
        public char C { get; init; }
        public int I32 { get; init; }
        public uint U32 { get; init; }
        public long I64 { get; init; }
        public ulong U64 { get; init; }
        public float F { get; init; }
        public decimal M { get; init; }
        public int? N { get; init; }
        public Level Level { get; init; }
        public string Name { get; init; } = "";
    }

    private static readonly Numbers Match = new()
    {
        S8 = 5, U8 = 5, I16 = 5, U16 = 5, C = 'a', I32 = 5, U32 = 5, I64 = 5, F = 0.5f, M = 5, N = 5,
        Level = Level.Low, Name = "a"
    };

    private static readonly Numbers Miss = new() { C = 'b', Name = "b" };

    public static TheoryData<Expression<Func<Numbers, bool>>> Lossless => new()
    {
        n => n.S8 == 5,
        n => n.U8 == 5,
        n => n.I16 == 5,
        n => n.U16 == 5,
        n => n.C == 'a',
        n => n.I32 == 5L,
        n => n.U32 == 5L,
        n => n.I64 == 5m,
        n => n.F == 0.5,
        n => n.N == 5,
        n => n.Level == Level.Low
    };

    [Theory]
    [MemberData(nameof(Lossless))]
    public void A_Conversion_That_Loses_Nothing_Should_Be_Read_And_Keep_Its_Meaning(Expression<Func<Numbers, bool>> predicate)
    {
        FilterRule rule = Spec.Where(predicate).ToFilterRule();
        ISpecification<Numbers> reread = rule.ToSpecification<Numbers>();

        reread.IsSatisfiedBy(Match).ShouldBeTrue($"rule written: {rule}");
        reread.IsSatisfiedBy(Miss).ShouldBeFalse($"rule written: {rule}");
    }

    // A field, not a literal, so the compiler does not warn that the comparison is always false.
    private static readonly long TooBigForInt = 5_000_000_000L;

    public static TheoryData<Expression<Func<Numbers, bool>>> Lossy => new()
    {
        n => (int)n.M == 5,
        n => (int)n.N! == 5,
        n => (Level)n.I32 == Level.Low,
        n => n.I32 > 2.5,
        n => n.I32 == TooBigForInt
    };

    [Theory]
    [MemberData(nameof(Lossy))]
    public void A_Conversion_That_Changes_Values_Should_Be_Refused(Expression<Func<Numbers, bool>> predicate)
    {
        Should.Throw<NotSupportedException>(() => Spec.Where(predicate).ToFilterRule());
    }

    private static readonly Numbers Fives = new()
    {
        S8 = 5, U8 = 5, I16 = 5, U16 = 5, C = (char)5, I32 = 5, U32 = 5, I64 = 5, U64 = 5, F = 5, M = 5
    };

    // member converted to target, compared with 5 of the target type
    private static Expression<Func<Numbers, bool>> ConvertedEqualsFive(string member, Type target)
    {
        ParameterExpression n = Expression.Parameter(typeof(Numbers), "n");
        return Expression.Lambda<Func<Numbers, bool>>(
            Expression.Equal(
                Expression.Convert(Expression.Property(n, member), target),
                Expression.Constant(Convert.ChangeType(5, target), target)),
            n);
    }

    [Theory]
    [InlineData(nameof(Numbers.S8), typeof(short))]
    [InlineData(nameof(Numbers.S8), typeof(int))]
    [InlineData(nameof(Numbers.S8), typeof(long))]
    [InlineData(nameof(Numbers.S8), typeof(float))]
    [InlineData(nameof(Numbers.S8), typeof(double))]
    [InlineData(nameof(Numbers.S8), typeof(decimal))]
    [InlineData(nameof(Numbers.U8), typeof(short))]
    [InlineData(nameof(Numbers.U8), typeof(ushort))]
    [InlineData(nameof(Numbers.U8), typeof(int))]
    [InlineData(nameof(Numbers.U8), typeof(uint))]
    [InlineData(nameof(Numbers.U8), typeof(long))]
    [InlineData(nameof(Numbers.U8), typeof(ulong))]
    [InlineData(nameof(Numbers.U8), typeof(float))]
    [InlineData(nameof(Numbers.U8), typeof(double))]
    [InlineData(nameof(Numbers.U8), typeof(decimal))]
    [InlineData(nameof(Numbers.I16), typeof(int))]
    [InlineData(nameof(Numbers.I16), typeof(long))]
    [InlineData(nameof(Numbers.I16), typeof(float))]
    [InlineData(nameof(Numbers.I16), typeof(double))]
    [InlineData(nameof(Numbers.I16), typeof(decimal))]
    [InlineData(nameof(Numbers.U16), typeof(int))]
    [InlineData(nameof(Numbers.U16), typeof(uint))]
    [InlineData(nameof(Numbers.U16), typeof(long))]
    [InlineData(nameof(Numbers.U16), typeof(ulong))]
    [InlineData(nameof(Numbers.U16), typeof(float))]
    [InlineData(nameof(Numbers.U16), typeof(double))]
    [InlineData(nameof(Numbers.U16), typeof(decimal))]
    [InlineData(nameof(Numbers.C), typeof(int))]
    [InlineData(nameof(Numbers.C), typeof(uint))]
    [InlineData(nameof(Numbers.C), typeof(long))]
    [InlineData(nameof(Numbers.C), typeof(ulong))]
    [InlineData(nameof(Numbers.I32), typeof(long))]
    [InlineData(nameof(Numbers.I32), typeof(double))]
    [InlineData(nameof(Numbers.I32), typeof(decimal))]
    [InlineData(nameof(Numbers.U32), typeof(long))]
    [InlineData(nameof(Numbers.U32), typeof(ulong))]
    [InlineData(nameof(Numbers.U32), typeof(double))]
    [InlineData(nameof(Numbers.U32), typeof(decimal))]
    [InlineData(nameof(Numbers.I64), typeof(decimal))]
    [InlineData(nameof(Numbers.U64), typeof(decimal))]
    [InlineData(nameof(Numbers.F), typeof(double))]
    public void Every_Exact_Numeric_Widening_Should_Be_Read(string member, Type target)
    {
        FilterRule rule = Spec.Where(ConvertedEqualsFive(member, target)).ToFilterRule();

        rule.ToSpecification<Numbers>().IsSatisfiedBy(Fives).ShouldBeTrue($"rule written: {rule}");
    }

    [Theory]
    [InlineData(nameof(Numbers.S8), typeof(byte))]
    [InlineData(nameof(Numbers.U8), typeof(sbyte))]
    [InlineData(nameof(Numbers.I16), typeof(ushort))]
    [InlineData(nameof(Numbers.U16), typeof(short))]
    [InlineData(nameof(Numbers.C), typeof(double))]
    [InlineData(nameof(Numbers.I32), typeof(float))]
    [InlineData(nameof(Numbers.U32), typeof(int))]
    [InlineData(nameof(Numbers.I64), typeof(double))]
    [InlineData(nameof(Numbers.U64), typeof(double))]
    [InlineData(nameof(Numbers.F), typeof(decimal))]
    [InlineData(nameof(Numbers.M), typeof(double))]
    public void A_Numeric_Conversion_That_Can_Lose_Values_Should_Be_Refused(string member, Type target)
    {
        Should.Throw<NotSupportedException>(() => Spec.Where(ConvertedEqualsFive(member, target)).ToFilterRule());
    }

    [Fact]
    public void Sets_With_The_Default_Comparer_Should_Be_Read_As_Lists()
    {
        HashSet<string> names = ["a"];
        SortedSet<int> numbers = [5];

        Spec.Where<Numbers>(n => names.Contains(n.Name)).ToFilterRule().ToSpecification<Numbers>().IsSatisfiedBy(Match).ShouldBeTrue();
        Spec.Where<Numbers>(n => numbers.Contains(n.I32)).ToFilterRule().ToSpecification<Numbers>().IsSatisfiedBy(Match).ShouldBeTrue();
    }

    [Fact]
    public void A_Sorted_Set_With_Its_Own_Comparer_Should_Be_Refused()
    {
        SortedSet<string> names = new(StringComparer.OrdinalIgnoreCase) { "A" };

        Should.Throw<NotSupportedException>(() => Spec.Where<Numbers>(n => names.Contains(n.Name)).ToFilterRule());
    }
}
