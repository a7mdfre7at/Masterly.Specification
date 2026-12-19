using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Coverage for the BI-3.8 fix: a sort key counts as "cannot be null" only when every property on its
/// path is declared non-nullable, and counts as nullable when the application has switched
/// NullabilityInfoContext off. These tests flip a process-wide AppContext switch, so they run alone.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItP5FixCoverageSortNullabilityTests
{
    private const string Switch = "System.Reflection.NullabilityInfoContext.IsSupported";

    private sealed class Department
    {
        public required string Name { get; init; }
    }

    private sealed class Employee
    {
        public int Id { get; init; }

        public required Department Department { get; init; }

        public required string Name { get; init; }
    }

    [Fact]
    public void A_Key_Read_Through_Non_Nullable_Properties_Only_Should_Count_As_Not_Null()
    {
        // Department and Name are both declared non-nullable, so After: null is the first page.
        Spec.Query<Employee>().OrderBy(e => e.Department.Name).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
    }

    [Fact]
    public void A_Key_Should_Count_As_Nullable_When_Nullability_Information_Is_Switched_Off()
    {
        AppContext.SetSwitch(Switch, false);
        try
        {
            Spec.Query<Employee>().OrderBy(e => e.Name).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
        }
        finally
        {
            AppContext.SetSwitch(Switch, true);
        }

        Spec.Query<Employee>().OrderBy(e => e.Name).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
    }
}

