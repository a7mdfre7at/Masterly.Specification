using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 3: which keys the nullable annotation classifies as "cannot be null", and what a
/// PageRequest round trip does when such a key is null after all. A failing test is a defect.
/// </summary>
public class BreakItP3KeysetNullabilityTests
{
    private abstract class Keyed<TKey>
    {
        public TKey Key { get; init; } = default!;
    }

    private abstract class KeyedNotNull<TKey>
        where TKey : notnull
    {
        public TKey Key { get; init; } = default!;
    }

    private sealed class Row : Keyed<string?>
    {
        public int Id { get; init; }
    }

    private sealed class StrictRow : KeyedNotNull<string>
    {
        public int Id { get; init; }
    }

    private sealed class Manager
    {
        public required string Name { get; init; }
    }

    private sealed class Employee
    {
        public int Id { get; init; }

        public Manager? Manager { get; init; }

        public string? ManagerName => Manager?.Name;
    }

    private interface INamed
    {
        string Name { get; }
    }

    private sealed class Named(int id, string name) : INamed
    {
        public int Id => id;

        public string Name => name;
    }

    private static List<int> PageThrough<T>(Func<QuerySpecification<T>> ordered, IEnumerable<T> source, Func<T, int> id, Func<T, object?> key)
    {
        List<int> seen = [];
        object? after = null;

        for (int page = 0; page < 10; page++)
        {
            List<T> rows = [.. ordered().Page(new KeysetPage(after, 1)).Evaluate(source)];
            if (rows.Count == 0)
                break;

            seen.AddRange(rows.Select(id));
            after = key(rows[^1]);
        }

        return seen;
    }

    [Fact]
    public void Describe_Classification()
    {
        // AFTER present: null is a key to seek after. AFTER absent: null means the first page.
        Spec.Query<Row>().OrderBy(r => r.Key).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
        Spec.Query<StrictRow>().OrderBy(r => r.Key).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<INamed>().OrderBy(r => r.Name).Page(new KeysetPage(null, 1)).Describe().ShouldNotContain("AFTER");
        Spec.Query<Employee>().OrderBy(e => e.ManagerName).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
    }

    [Fact]
    public void A_Key_Read_Through_A_Nullable_Member_Should_Count_As_Nullable()
    {
        // Manager is declared nullable, so the path can be null whatever Name is declared as.
        Spec.Query<Employee>().OrderBy(e => e.Manager!.Name).Page(new KeysetPage(null, 1)).Describe().ShouldContain("AFTER");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Paging_By_PageRequest_Should_End_When_A_Generic_Key_Holds_Null(bool descending)
    {
        List<Row> rows = [new() { Id = 1, Key = null }, new() { Id = 2, Key = "b" }, new() { Id = 3, Key = "c" }];

        List<int> seen = PageThrough(
            () => descending ? Spec.Query<Row>().OrderByDescending(r => r.Key) : Spec.Query<Row>().OrderBy(r => r.Key),
            rows, r => r.Id, r => r.Key);

        seen.Count.ShouldBeLessThanOrEqualTo(3);
    }
}
