using Shouldly;

namespace Masterly.Specification.UnitTests;

public class DiagnosticsRegressionTests
{
    private sealed record Person(string? Name, int Age);

    private readonly struct Flag(bool on)
    {
        public bool On { get; } = on;

        public static bool operator !(Flag flag) => !flag.On;
    }

    private sealed record Switch(Flag Power);

    [Fact]
    public void Evaluate_Should_Short_Circuit_Like_The_Expression()
    {
        ISpecification<Person> longName = Spec.Where<Person>(p => p.Name != null && p.Name.Length > 3);
        ISpecification<Person> unnamedOrLong = Spec.Where<Person>(p => p.Name == null || p.Name.Length > 3);

        EvaluationResult unnamed = longName.Evaluate(new Person(null, 30));
        unnamed.IsSatisfied.ShouldBeFalse();
        unnamed.Details.Count.ShouldBe(1);

        unnamedOrLong.Evaluate(new Person(null, 30)).IsSatisfied.ShouldBeTrue();
        longName.Evaluate(new Person("Alice", 30)).IsSatisfied.ShouldBeTrue();
        longName.Evaluate(new Person("Alice", 30)).Details.Count.ShouldBe(2);
    }

    [Fact]
    public void Evaluate_Should_Treat_A_User_Defined_Not_Operator_As_A_Condition()
    {
        ISpecification<Switch> off = Spec.Where<Switch>(s => !s.Power);

        off.Evaluate(new Switch(new Flag(false))).IsSatisfied.ShouldBeTrue();
        off.Evaluate(new Switch(new Flag(true))).IsSatisfied.ShouldBeFalse();
    }

    [Fact]
    public void Evaluate_Should_Handle_Array_Contains_Written_In_A_Lambda()
    {
        int[] ages = [18, 21];
        ISpecification<Person> spec = Spec.Where<Person>(p => ages.Contains(p.Age));

        spec.Evaluate(new Person("A", 21)).IsSatisfied.ShouldBeTrue();
        spec.Evaluate(new Person("A", 22)).IsSatisfied.ShouldBeFalse();
    }
}
