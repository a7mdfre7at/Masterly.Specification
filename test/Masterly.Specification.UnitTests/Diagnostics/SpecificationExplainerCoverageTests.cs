using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SpecificationExplainerCoverageTests
{
    private sealed record Customer(string Name);

    private readonly struct Flag(bool value)
    {
        public bool Value { get; } = value;

        // A user-defined "!" that returns bool: a condition of its own, not a negation.
        public static bool operator !(Flag flag) => !flag.Value;
    }

    private sealed record Order(int Id, decimal Total, string Status, bool IsPriority, Customer Customer, List<int> Lines, Flag Flag);

    private static Order Sample(int id = 5, bool isPriority = true, bool flag = false) =>
        new(id, 150m, " Open ", isPriority, new Customer("Ann"), [1, 7], new Flag(flag));

    [Fact]
    public void Explain_Should_Spell_Out_Every_Comparison_Operator()
    {
        Spec.Where<Order>(o => o.Id >= 1).Explain().ShouldBe("Id >= 1");
        Spec.Where<Order>(o => o.Id < 2).Explain().ShouldBe("Id < 2");
        Spec.Where<Order>(o => o.Id <= 3).Explain().ShouldBe("Id <= 3");
        Spec.Where<Order>(o => o.Id + 1 == 2).Explain().ShouldBe("Id + 1 == 2");
    }

    [Fact]
    public void Explain_Should_Name_Other_Binary_Operators_By_Node_Type()
    {
        Spec.Where<Order>(o => o.Id - 1 == 0).Explain().ShouldBe("Id Subtract 1 == 0");
        Spec.Where<Order>(o => o.Id * 2 > 4).Explain().ShouldBe("Id Multiply 2 > 4");
    }

    [Fact]
    public void Explain_Should_Hide_Conversions_And_Name_Other_Unary_Operators()
    {
        Spec.Where<Order>(o => (long)o.Id > 5L).Explain().ShouldBe("Id > 5");
        Spec.Where<Order>(o => -o.Id < 0).Explain().ShouldBe("Negate(Id) < 0");
    }

    [Fact]
    public void Explain_Should_Show_Instance_Method_Calls_With_And_Without_Arguments()
    {
        Spec.Where<Order>(o => o.Status.StartsWith("P")).Explain().ShouldBe("Status.StartsWith(P)");
        Spec.Where<Order>(o => o.Status.Trim() == "Open").Explain().ShouldBe("Status.Trim() == Open");
    }

    [Fact]
    public void Explain_Should_Show_Nested_Lambdas_And_Their_Parameters()
    {
        Spec.Where<Order>(o => o.Lines.Any(l => l > 5)).Explain().ShouldBe("Any(Lines, l > 5)");
    }

    [Fact]
    public void Explain_Should_Show_Nested_And_Static_Members()
    {
        Spec.Where<Order>(o => o.Customer.Name == "Ann").Explain().ShouldBe("Customer.Name == Ann");
        Spec.Where<Order>(o => o.Status != string.Empty).Explain().ShouldBe("Status != Empty");
        Spec.Where<Order>(o => o.Customer == null).Explain().ShouldBe("Customer == null");
    }

    [Fact]
    public void Explain_Should_Describe_A_Conditional_Expression()
    {
        var spec = Spec.Where<Order>(o => o.IsPriority ? o.Total > 100 : o.Total > 500);

        spec.Explain().ShouldBe("IF (IsPriority) THEN Total > 100 ELSE Total > 500");
    }

    [Fact]
    public void Explain_Should_Describe_A_User_Defined_Not_Operator()
    {
        Spec.Where<Order>(o => !o.Flag).Explain().ShouldBe("NOT (Flag)");
    }

    [Fact]
    public void Evaluate_Should_Stop_At_The_First_Satisfied_Term_Of_An_Or()
    {
        var spec = Spec.Where<Order>(o => o.Id > 0 || o.Total > 1000);

        var result = spec.Evaluate(Sample());

        result.IsSatisfied.ShouldBeTrue();
        result.Details.Select(d => d.Condition).ShouldBe(["Id > 0"]);
    }

    [Fact]
    public void Evaluate_Should_Evaluate_Both_Terms_Of_An_Or_When_The_First_Fails()
    {
        var spec = Spec.Where<Order>(o => o.Id > 10 || o.Total > 100);

        var result = spec.Evaluate(Sample());

        result.IsSatisfied.ShouldBeTrue();
        result.GetFailureReasons().ShouldBe(["Id > 10: FAILED"]);
        result.GetPassedConditions().ShouldBe(["Total > 100: PASSED"]);
    }

    [Fact]
    public void Evaluate_Should_Treat_A_User_Defined_Not_Operator_As_One_Condition()
    {
        var spec = Spec.Where<Order>(o => !o.Flag);

        var passed = spec.Evaluate(Sample(flag: false));
        var failed = spec.Evaluate(Sample(flag: true));

        passed.IsSatisfied.ShouldBeTrue();
        passed.Details.Count.ShouldBe(1);
        passed.Details[0].Condition.ShouldBe("NOT (Flag)");
        failed.IsSatisfied.ShouldBeFalse();
        failed.Details[0].Passed.ShouldBeFalse();
    }

    [Fact]
    public void Evaluate_Should_Negate_The_Outcome_Of_A_Boolean_Not()
    {
        var spec = Spec.Where<Order>(o => !(o.Id > 3 && o.IsPriority));

        var result = spec.Evaluate(Sample(id: 5, isPriority: false));

        result.IsSatisfied.ShouldBeTrue();
        result.GetPassedConditions().ShouldBe(["Id > 3: PASSED"]);
        result.GetFailureReasons().ShouldBe(["IsPriority: FAILED"]);
        spec.Explain().ShouldBe("NOT ((Id > 3) AND (IsPriority))");
    }

    [Fact]
    public void Evaluate_Should_Evaluate_A_Conditional_As_A_Single_Condition()
    {
        var spec = Spec.Where<Order>(o => o.IsPriority ? o.Total > 100 : o.Total > 500);

        var result = spec.Evaluate(Sample(isPriority: false));

        result.IsSatisfied.ShouldBeFalse();
        result.GetFailureReasons().ShouldBe(["IF (IsPriority) THEN Total > 100 ELSE Total > 500: FAILED"]);
    }

    [Fact]
    public void Explainer_Should_Reject_A_Null_Specification()
    {
        Should.Throw<ArgumentNullException>(() => SpecificationExplainer.Explain<Order>(null!))
            .ParamName.ShouldBe("specification");
        Should.Throw<ArgumentNullException>(() => SpecificationExplainer.Evaluate<Order>(null!, Sample()))
            .ParamName.ShouldBe("specification");
    }

    [Fact]
    public void EvaluationDetail_Should_Show_The_Actual_Value_Of_A_Failed_Condition()
    {
        var failed = new EvaluationDetail("Age > 18", false, 12, 18);
        var passed = new EvaluationDetail("Age > 18", true, 30, 18);
        var withoutValue = new EvaluationDetail("Age > 18", false);

        failed.ToString().ShouldBe("Age > 18: FAILED (actual: 12)");
        failed.ActualValue.ShouldBe(12);
        failed.ExpectedValue.ShouldBe(18);
        passed.ToString().ShouldBe("Age > 18: PASSED");
        withoutValue.ToString().ShouldBe("Age > 18: FAILED");
    }

    [Fact]
    public void EvaluationResult_Should_Treat_Null_Details_As_Empty()
    {
        var result = new EvaluationResult(true, null);

        result.Details.ShouldBeEmpty();
        result.Summary.ShouldBe("PASSED");
    }
}
