using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class FilterDecompilerCoverageTests
{
    private enum Status
    {
        Active,
        Closed
    }

    private sealed record Address(string City);

    private sealed class Row
    {
        public int Age { get; init; }
        public int Visits { get; init; }
        public int? Score { get; init; }
        public string Name { get; init; } = "";
        public bool Active { get; init; }
        public Status Status { get; init; }
        public List<Status> History { get; init; } = [];
        public List<string> Tags { get; init; } = [];
        public Address? Address { get; init; }
    }

    private static class Settings
    {
        public static bool Enabled { get; set; } = true;
        public static int Limit { get; set; } = 5;
    }

    private static string Text(Expression<Func<Row, bool>> predicate) => Spec.Where(predicate).ToFilterString();

    private static void ShouldBeUnsupported(Expression<Func<Row, bool>> predicate, string shown)
    {
        var spec = Spec.Where(predicate);

        Should.Throw<NotSupportedException>(() => spec.ToFilterRule()).Message.ShouldBe(
            $"'{shown}' cannot be expressed as a filter rule. Supported conditions compare a member with a value, "
            + "test it for null, test a string with Contains/StartsWith/EndsWith, or test membership in a list.");
        spec.TryToFilterRule(out var rule).ShouldBeFalse();
        rule.ShouldBeNull();
    }

    private static readonly ParameterExpression X = Expression.Parameter(typeof(Row), "x");

    [Fact]
    public void Constant_Predicates_Should_Become_Empty_Groups()
    {
        Spec.Any<Row>().ToFilterString().ShouldBe("true");
        Spec.None<Row>().ToFilterString().ShouldBe("false");
        Spec.Any<Row>().ToFilterRule().IsGroup.ShouldBeTrue();
    }

    [Fact]
    public void A_Value_Written_First_Should_Be_Mirrored_So_The_Field_Comes_First()
    {
        Text(x => 5 < x.Age).ShouldBe("Age > 5");
        Text(x => 5 <= x.Age).ShouldBe("Age >= 5");
        Text(x => 5 > x.Age).ShouldBe("Age < 5");
        Text(x => 5 >= x.Age).ShouldBe("Age <= 5");
        Text(x => 5 == x.Age).ShouldBe("Age == 5");
        Text(x => 5 != x.Age).ShouldBe("Age != 5");
    }

    [Fact]
    public void Inequality_Should_Become_The_Ne_Operator()
    {
        var rule = Spec.Where<Row>(x => x.Age != 5).ToFilterRule();

        rule.Operator.ShouldBe("ne");
        rule.Value.ShouldBe(5);
    }

    [Fact]
    public void Enum_Values_In_Lists_Should_Be_Written_By_Name()
    {
        var statuses = new List<Status> { Status.Active, Status.Closed };

        Text(x => statuses.Contains(x.Status)).ShouldBe("Status in ('Active', 'Closed')");
        Text(x => x.History.Contains(Status.Closed)).ShouldBe("History contains 'Closed'");
    }

    [Fact]
    public void A_Value_That_Is_Not_A_Number_Should_Be_Kept_For_An_Enum_Member()
    {
        // (object)x.Status == (object)"Closed": the value cannot become an enum member, so it is kept as it is.
        var body = Expression.Equal(
            Expression.Convert(Expression.Property(X, nameof(Row.Status)), typeof(object)),
            Expression.Constant("Closed", typeof(object)));

        var rule = Spec.Where(Expression.Lambda<Func<Row, bool>>(body, X)).ToFilterRule();

        rule.Field.ShouldBe("Status");
        rule.Operator.ShouldBe("eq");
        rule.Value.ShouldBe("Closed");
    }

    [Fact]
    public void An_Ordering_Against_Null_Should_Be_Unsupported()
    {
        var body = Expression.GreaterThan(Expression.Property(X, nameof(Row.Score)), Expression.Constant(null, typeof(int?)));

        ShouldBeUnsupported(Expression.Lambda<Func<Row, bool>>(body, X), "Score > null");
    }

    [Fact]
    public void A_Comparison_Between_Two_Members_Should_Be_Unsupported()
    {
        ShouldBeUnsupported(x => x.Age == x.Visits, "Age == Visits");
    }

    [Fact]
    public void A_Comparison_Without_A_Member_Should_Be_Unsupported()
    {
        ShouldBeUnsupported(x => Settings.Limit == 5, "Settings.Limit == 5");
    }

    [Fact]
    public void A_Conditional_Should_Be_Unsupported()
    {
        ShouldBeUnsupported(x => x.Active ? x.Age > 1 : x.Age > 2, "(Active ? Age > 1 : Age > 2)");
    }

    [Fact]
    public void A_Method_Other_Than_Contains_Should_Be_Unsupported()
    {
        ShouldBeUnsupported(x => x.Name.Equals("a"), "Name.Equals(\"a\")");
    }

    [Fact]
    public void Contains_With_Extra_Arguments_Should_Be_Unsupported()
    {
        var names = new List<string> { "a" };

        ShouldBeUnsupported(x => x.Name.Contains("a", StringComparison.Ordinal), "Name.Contains(\"a\", StringComparison.Ordinal)");
        ShouldBeUnsupported(x => names.Contains(x.Name, StringComparer.Ordinal), "[\"a\"].Contains(Name, StringComparer.Ordinal)");
    }

    [Fact]
    public void Contains_Between_Two_Members_Should_Be_Unsupported()
    {
        ShouldBeUnsupported(x => x.Tags.Contains(x.Name), "Tags.Contains(Name)");
    }

    [Fact]
    public void Contains_Without_A_Member_Should_Be_Unsupported()
    {
        var names = new List<string> { "a" };

        ShouldBeUnsupported(x => names.Contains("a"), "[\"a\"].Contains(\"a\")");
    }

    [Fact]
    public void A_Static_Boolean_Should_Be_Unsupported()
    {
        ShouldBeUnsupported(x => Settings.Enabled, "Settings.Enabled");
    }

    [Fact]
    public void Nested_Members_Should_Become_Dotted_Paths()
    {
        Text(x => x.Address!.City == "Amman").ShouldBe("Address.City == 'Amman'");
        Text(x => x.Score.HasValue && x.Score.Value > 3).ShouldBe("Score is not null and Score > 3");
    }
}
