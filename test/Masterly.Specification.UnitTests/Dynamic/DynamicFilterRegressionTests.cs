using Shouldly;

namespace Masterly.Specification.UnitTests;

public class DynamicFilterRegressionTests
{
    private sealed class Measurement
    {
        public double Ratio { get; init; }
        public float Weight { get; init; }
        public List<string>? Tags { get; init; }
    }

    private class Coded
    {
        public int Code { get; init; }
    }

    private sealed class Relabelled : Coded
    {
        public new string Code { get; init; } = "";
    }

    private readonly struct Switch(bool on)
    {
        public bool On { get; } = on;

        public static bool operator !(Switch value) => !value.On;
    }

    private sealed record Device(string Name, Switch Power);

    [Theory]
    [InlineData(0.30000000000000004)]
    [InlineData(123456789.12345679)]
    [InlineData(1.5)]
    [InlineData(-0.1)]
    [InlineData(1e-30)]
    [InlineData(1.7976931348623157E+308)]
    [InlineData(double.Epsilon)]
    public void A_Double_Should_Survive_A_Round_Trip_Through_Filter_Text(double value)
    {
        ISpecification<Measurement> original = Spec.Where<Measurement>(m => m.Ratio == value);

        string text = original.ToFilterString();
        ISpecification<Measurement> reparsed = Spec.Parse<Measurement>(text);

        reparsed.IsSatisfiedBy(new Measurement { Ratio = value }).ShouldBeTrue(text);
        reparsed.IsSatisfiedBy(new Measurement { Ratio = Math.BitIncrement(value) }).ShouldBeFalse(text);
    }

    [Fact]
    public void Floating_Point_Values_Should_Be_Written_In_Their_Shortest_Exact_Form()
    {
        FilterRule.Condition("Ratio", "eq", 0.1).ToString().ShouldBe("Ratio == 0.1");
        FilterRule.Condition("Weight", "eq", 0.1f).ToString().ShouldBe("Weight == 0.1");
        FilterRule.Condition("Ratio", "eq", 123456789.12345679).ToString().ShouldBe("Ratio == 123456789.12345679");
        FilterRule.Condition("Ratio", "eq", double.NaN).ToString().ShouldBe("Ratio == 'NaN'");

        Spec.Parse<Measurement>(FilterRule.Condition("Weight", "eq", 0.1f).ToString())
            .IsSatisfiedBy(new Measurement { Weight = 0.1f }).ShouldBeTrue();
    }

    [Fact]
    public void Contains_On_A_Null_Collection_Should_Be_False_Not_An_Error()
    {
        ISpecification<Measurement> parsed = Spec.Parse<Measurement>("Tags contains 'vip'");
        ISpecification<Measurement> guarded = Spec.Where<Measurement>(m => m.Tags != null && m.Tags.Contains("vip"));
        ISpecification<Measurement> roundTripped = Spec.Parse<Measurement>(guarded.ToFilterString());

        Measurement[] samples = [new() { Tags = null }, new() { Tags = [] }, new() { Tags = ["vip"] }];

        samples.Select(parsed.IsSatisfiedBy).ShouldBe([false, false, true]);
        samples.Select(roundTripped.IsSatisfiedBy).ShouldBe(samples.Select(guarded.IsSatisfiedBy));
        guarded.ToFilterString().ShouldBe("Tags contains 'vip'");
    }

    [Fact]
    public void A_Member_Name_That_Is_Ambiguous_Should_Be_A_Parse_Error()
    {
        bool parsed = Spec.TryParse<Relabelled>("Code == 'x'", out ISpecification<Relabelled>? specification, out string? error);

        parsed.ShouldBeFalse();
        specification.ShouldBeNull();
        error.ShouldNotBeNull().ShouldContain("Ambiguous");
        Should.Throw<SpecificationParseException>(() => Spec.Parse<Relabelled>("Code == 'x'"));
    }

    private sealed class Faceless
    {
        public override string? ToString() => null;
    }

    [Fact]
    public void A_Value_Whose_ToString_Returns_Null_Should_Be_Written_As_Empty_Text()
    {
        FilterRule.Condition("Name", "eq", new Faceless()).ToString().ShouldBe("Name == ''");
    }

    [Fact]
    public void A_User_Defined_Not_Operator_Should_Be_Treated_As_A_Condition()
    {
        Device on = new("lamp", new Switch(true));
        Device off = new("fan", new Switch(false));

        ISpecification<Device> isOff = Spec.Where<Device>(d => !d.Power);
        ISpecification<Device> isOn = isOff.Not();

        isOff.ToTree().IsLeaf.ShouldBeTrue();
        isOff.Describe().ShouldNotBeNullOrWhiteSpace();
        isOff.Trace(off).IsSatisfied.ShouldBeTrue();
        isOff.Trace(on).IsSatisfied.ShouldBeFalse();
        isOff.Analyze().Conditions.Count.ShouldBe(1);

        isOn.ToTree().Kind.ShouldBe(SpecificationNodeKind.Not);
        isOn.Simplify().IsSatisfiedBy(on).ShouldBeTrue();
        isOn.Simplify().IsSatisfiedBy(off).ShouldBeFalse();
        isOn.Not().Simplify().IsSatisfiedBy(off).ShouldBeTrue();
    }
}
