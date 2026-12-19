namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

// Entity Framework's query options and includes are constrained to reference types, while the
// evaluation steps accept any type. A value type is refused with an explanation.
public sealed class EntityQueryOperationsCoverageTests
{
    private struct Point
    {
        public int X { get; set; }
    }

    private static readonly IQueryable<int> Numbers = new[] { 1, 2, 3 }.AsQueryable();

    public static TheoryData<string> Options => ["AsNoTracking", "AsNoTrackingWithIdentityResolution", "AsTracking", "AsSplitQuery", "IgnoreAutoIncludes"];

    private static QuerySpecification<int> WithOption(string option) => option switch
    {
        "AsNoTracking" => Spec.Query<int>().AsNoTracking(),
        "AsNoTrackingWithIdentityResolution" => Spec.Query<int>().AsNoTrackingWithIdentityResolution(),
        "AsTracking" => Spec.Query<int>().AsTracking(),
        "AsSplitQuery" => Spec.Query<int>().AsSplitQuery(),
        _ => Spec.Query<int>().IgnoreAutoIncludes()
    };

    [Theory]
    [MemberData(nameof(Options))]
    public void A_Query_Option_On_A_Value_Type_Should_Be_Refused(string option)
    {
        var exception = Should.Throw<InvalidOperationException>(() => QueryOptionsStep.Instance.Apply(Numbers, WithOption(option)));

        exception.Message.ShouldBe($"{option} applies to entity types only, and Int32 is not a reference type.");
        exception.InnerException.ShouldBeOfType<ArgumentException>();
    }

    [Fact]
    public void IgnoreQueryFilters_On_A_Value_Type_Should_Be_Refused()
    {
        var exception = Should.Throw<InvalidOperationException>(
            () => SpecificationEvaluator.Default.Evaluate(Numbers, Spec.Query<int>().IgnoreQueryFilters()));

        exception.Message.ShouldBe("IgnoreQueryFilters applies to entity types only, and Int32 is not a reference type.");
    }

    [Fact]
    public void A_Path_Include_On_A_Value_Type_Should_Be_Refused()
    {
        var exception = Should.Throw<InvalidOperationException>(() => IncludeStep.Instance.Apply(Numbers, Spec.Query<int>().Include("Value")));

        exception.Message.ShouldBe("Include applies to entity types only, and Int32 is not a reference type.");
    }

    [Fact]
    public void An_Expression_Include_On_A_Value_Type_Should_Be_Refused()
    {
        IQueryable<Point> points = new[] { new Point { X = 1 } }.AsQueryable();

        var exception = Should.Throw<InvalidOperationException>(() => IncludeStep.Instance.Apply(points, Spec.Query<Point>().Include(p => p.X)));

        exception.Message.ShouldBe("Include applies to entity types only, and Point is not a reference type.");
        exception.InnerException.ShouldBeOfType<ArgumentException>();
    }

    [Fact]
    public void Steps_Without_Anything_To_Apply_Should_Accept_A_Value_Type()
    {
        IncludeStep.Instance.Apply(Numbers, Spec.Query<int>()).ShouldBeSameAs(Numbers);
        QueryOptionsStep.Instance.Apply(Numbers, Spec.Query<int>()).ShouldBeSameAs(Numbers);
    }
}
