using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Coverage for the BI-6.21 fix: a value-type sort key read through a link that can be null is paged as a
/// nullable key, and one read through declared non-nullable links is not. One test flips a process-wide
/// AppContext switch, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItP6FixCoverageSortNullabilityTests
{
    private const string Switch = "System.Reflection.NullabilityInfoContext.IsSupported";

    private sealed class Department
    {
        public int Rank { get; init; }
    }

    private sealed class Employee
    {
        public required Department Department { get; init; }

        public Department? Mentor { get; init; }
    }

    [Fact]
    public void A_Value_Key_Read_Through_A_Non_Nullable_Navigation_Should_Count_As_Not_Null()
    {
        Spec.Query<Employee>().OrderBy(e => e.Department.Rank).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
    }

    [Fact]
    public void A_Value_Key_Read_Through_An_Optional_Navigation_Should_Count_As_Nullable()
    {
        Spec.Query<Employee>().OrderBy(e => e.Mentor!.Rank).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
    }

    [Fact]
    public void A_Value_Key_Through_A_Navigation_Should_Count_As_Nullable_When_Nullability_Information_Is_Switched_Off()
    {
        AppContext.SetSwitch(Switch, false);
        try
        {
            Spec.Query<Employee>().OrderBy(e => e.Department.Rank).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
        }
        finally
        {
            AppContext.SetSwitch(Switch, true);
        }
    }
}
