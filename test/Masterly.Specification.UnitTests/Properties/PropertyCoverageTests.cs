using Shouldly;

namespace Masterly.Specification.UnitTests;

public class PropertyCoverageTests
{
    // Implements IComparable<T> with a public CompareTo but defines no comparison operators.
    private readonly record struct Level(int Value) : IComparable<Level>
    {
        public int CompareTo(Level other) => Value.CompareTo(other.Value);
    }

    // A reference type that is only comparable through IComparable<T>.
    private sealed class Grade(string letter) : IComparable<Grade>
    {
        public string Letter { get; } = letter;

        public int CompareTo(Grade? other) => other is null ? 1 : string.CompareOrdinal(Letter, other.Letter);
    }

    private sealed record Person(string Name, string? Nickname, int Age, Level Level, Grade? Grade, string? City);

    private static readonly Person[] People =
    [
        new("Alice", "Ali", 30, new Level(3), new Grade("A"), "Amman"),
        new("bob", null, 17, new Level(1), new Grade("C"), null),
        new("Carol", "", 45, new Level(5), null, "Paris"),
        new("Dave", "   ", 65, new Level(2), new Grade("B"), "amman")
    ];

    private static string[] Names(ISpecification<Person> spec)
    {
        string[] queried = People.AsQueryable().Where(spec.ToExpression()).Select(p => p.Name).ToArray();
        People.Where(spec.IsSatisfiedBy).Select(p => p.Name).ToArray().ShouldBe(queried);
        return queried;
    }

    // ---- PropertySpecification ----

    [Fact]
    public void Constructor_Should_Reject_A_Null_Selector()
    {
        Should.Throw<ArgumentNullException>(() => new PropertySpecification<Person, int>(null!))
            .ParamName.ShouldBe("propertySelector");
    }

    [Fact]
    public void NotIn_With_A_Sequence_Should_Exclude_The_Values()
    {
        IEnumerable<int> ages = new List<int> { 17, 65 };

        Names(Property<Person>.For(p => p.Age).NotIn(ages)).ShouldBe(["Alice", "Carol"]);
    }

    [Fact]
    public void Matches_Should_Keep_Parameters_Of_Nested_Lambdas()
    {
        ISpecification<Person> spec = Property<Person>.For(p => p.Name).Matches(n => n.Any(c => c == 'o'));

        Names(spec).ShouldBe(["bob", "Carol"]);
        spec.ToExpression().Parameters.Single().Name.ShouldBe("p");
    }

    // ---- StringPropertyExtensions ----

    [Fact]
    public void EqualsIgnoreCase_Should_Match_Regardless_Of_Case()
    {
        Names(Property<Person>.For(p => p.Name).EqualsIgnoreCase("BOB")).ShouldBe(["bob"]);
        Names(Property<Person>.For(p => p.Name).EqualsIgnoreCase("alice")).ShouldBe(["Alice"]);
    }

    [Fact]
    public void EqualsIgnoreCase_Should_Compare_Against_Null_When_The_Value_Is_Null()
    {
        ISpecification<Person> spec = Property<Person>.For(p => p.Name).EqualsIgnoreCase(null!);

        Names(spec).ShouldBeEmpty();
        spec.ToExpression().ToString().ShouldBe("p => (p.Name.ToLower() == null)");
    }

    [Fact]
    public void ContainsIgnoreCase_Should_Match_Regardless_Of_Case()
    {
        Names(Property<Person>.For(p => p.Name).ContainsIgnoreCase("AR")).ShouldBe(["Carol"]);
        Names(Property<Person>.For(p => p.Name).ContainsIgnoreCase("B")).ShouldBe(["bob"]);
    }

    [Fact]
    public void String_Method_Specifications_Should_Reject_A_Null_Value()
    {
        // Regression: a null value used to become an object-typed constant, which Expression.Call
        // rejected with an ArgumentException about System.Object instead of naming the argument.
        PropertySpecification<Person, string> name = Property<Person>.For(p => p.Name);

        Should.Throw<ArgumentNullException>(() => name.ContainsIgnoreCase(null!)).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => name.StartsWith(null!)).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => name.EndsWith(null!)).ParamName.ShouldBe("value");
        Should.Throw<ArgumentNullException>(() => name.Contains(null!)).ParamName.ShouldBe("value");
    }

    [Fact]
    public void IsNotNullOrEmpty_Should_Exclude_Null_And_Empty_Strings()
    {
        Names(Property<Person>.For(p => p.Nickname!).IsNotNullOrEmpty()).ShouldBe(["Alice", "Dave"]);
        Names(Property<Person>.For(p => p.Nickname!).IsNullOrEmpty()).ShouldBe(["bob", "Carol"]);
    }

    [Fact]
    public void HasContent_Should_Exclude_Whitespace()
    {
        Names(Property<Person>.For(p => p.Nickname!).HasContent()).ShouldBe(["Alice"]);
    }

    [Fact]
    public void HasLengthBetween_Should_Include_Both_Bounds()
    {
        Names(Property<Person>.For(p => p.Name).HasLengthBetween(4, 5)).ShouldBe(["Alice", "Carol", "Dave"]);
        Names(Property<Person>.For(p => p.Name).HasLengthBetween(3, 3)).ShouldBe(["bob"]);
        Property<Person>.For(p => p.Name).HasLengthBetween(1, 2).ToExpression().ToString()
            .ShouldBe("p => ((p.Name.Length >= 1) AndAlso (p.Name.Length <= 2))");
    }

    [Fact]
    public void String_Methods_Should_Reject_A_Null_Property()
    {
        PropertySpecification<Person, string> property = null!;

        Should.Throw<ArgumentNullException>(() => property.StartsWith("a")).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.EndsWith("a")).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.Contains("a")).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.EqualsIgnoreCase("a")).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.ContainsIgnoreCase("a")).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.IsNullOrEmpty()).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.IsNotNullOrEmpty()).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.IsNullOrWhiteSpace()).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.HasContent()).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.HasLength(1)).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.HasLengthBetween(1, 2)).ParamName.ShouldBe("property");
    }

    // ---- ComparablePropertyExtensions ----

    [Fact]
    public void OutsideRange_Should_Exclude_Both_Bounds()
    {
        Names(Property<Person>.For(p => p.Age).OutsideRange(30, 45)).ShouldBe(["bob", "Dave"]);
        Names(Property<Person>.For(p => p.Name).OutsideRange("Bz", "D")).ShouldBe(["Alice", "bob", "Dave"]);
    }

    [Fact]
    public void Comparisons_Should_Call_CompareTo_On_A_Value_Type_Without_Operators()
    {
        PropertySpecification<Person, Level> level = Property<Person>.For(p => p.Level);

        Names(level.GreaterThan(new Level(2))).ShouldBe(["Alice", "Carol"]);
        Names(level.LessThanOrEqual(new Level(2))).ShouldBe(["bob", "Dave"]);
        Names(level.InRange(new Level(2), new Level(3))).ShouldBe(["Alice", "Dave"]);
        level.GreaterThan(new Level(2)).ToExpression().ToString()
            .ShouldBe("p => (p.Level.CompareTo(Level { Value = 2 }) > 0)");
    }

    [Fact]
    public void Comparisons_Should_Use_The_Default_Comparer_For_A_Reference_Type_Without_Operators()
    {
        PropertySpecification<Person, Grade> grade = Property<Person>.For(p => p.Grade!);

        // Comparer<T>.Default orders null before every value.
        Names(grade.LessThan(new Grade("B"))).ShouldBe(["Alice", "Carol"]);
        Names(grade.GreaterThanOrEqual(new Grade("B"))).ShouldBe(["bob", "Dave"]);
        Names(grade.InRangeExclusive(new Grade("A"), new Grade("C"))).ShouldBe(["Dave"]);
        grade.LessThan(new Grade("B")).ToExpression().Body.ShouldBeAssignableTo<System.Linq.Expressions.BinaryExpression>()
            .Left.ShouldBeAssignableTo<System.Linq.Expressions.MethodCallExpression>().Method.Name.ShouldBe("Compare");
    }

    [Fact]
    public void Comparable_Methods_Should_Reject_A_Null_Property()
    {
        PropertySpecification<Person, int> property = null!;

        Should.Throw<ArgumentNullException>(() => property.GreaterThan(1)).ParamName.ShouldBe("property");
        Should.Throw<ArgumentNullException>(() => property.OutsideRange(1, 2)).ParamName.ShouldBe("property");
    }

    [Fact]
    public void HasLength_Should_Match_The_Exact_Length()
    {
        Names(Property<Person>.For(p => p.Name).HasLength(5)).ShouldBe(["Alice", "Carol"]);
        Names(Property<Person>.For(p => p.Name).HasLength(3)).ShouldBe(["bob"]);
        Names(Property<Person>.For(p => p.Name).HasLength(0)).ShouldBeEmpty();
        Property<Person>.For(p => p.Name).HasLength(4).ToExpression().ToString().ShouldBe("p => (p.Name.Length == 4)");
    }
}
