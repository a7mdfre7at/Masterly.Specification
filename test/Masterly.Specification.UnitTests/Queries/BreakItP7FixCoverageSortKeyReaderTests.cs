using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it p7 fixes: the node kinds of the sort key reader that the SQLite sweep cannot reach, because EF Core does not
/// translate them (array members, fields, a try block, a lambda given to a method that is not a LINQ operator, and the
/// LINQ operators the reader leaves as C# reads them). Row 1 has no owner. The nullability of keys depends on a
/// process-wide AppContext switch that other tests flip, so these share the collection of the BI-3.8 coverage tests.
/// </summary>
[Collection(nameof(BreakItP5FixCoverageSortNullabilityCollection))]
public class BreakItP7FixCoverageSortKeyReaderTests
{
    private sealed class Row
    {
        public int Id { get; init; }

        public Owner? Owner { get; init; }

        public List<Row> Children { get; init; } = [];
    }

    private sealed class Owner
    {
        public int Field;

        public string Label = "";

        public int[] Scores { get; init; } = [];

        public List<string> Tags { get; init; } = [];
    }

    private static readonly List<Row> Rows =
    [
        new() { Id = 1 },
        new() { Id = 2, Owner = new() { Field = 5, Label = "b", Scores = [5], Tags = ["bb"] } },
        new() { Id = 3, Owner = new() { Field = 1, Label = "a", Scores = [1], Tags = ["a"] } }
    ];

    // Every child has an owner, so C# and SQL read these the same way.
    private static readonly List<Row> Parents =
    [
        new() { Id = 1, Children = [new() { Owner = new() { Field = 2 } }, new() { Owner = new() { Field = 2 } }] },
        new() { Id = 2, Children = [new() { Owner = new() { Field = 1 } }] },
        new() { Id = 3, Children = [new() { Owner = new() { Field = 1 } }, new() { Owner = new() { Field = 3 } }, new() { Owner = new() { Field = 4 } }] }
    ];

    private static readonly List<int> Ones = [1];

    private static List<int> Evaluated<TKey>(Expression<Func<Row, TKey>> key, List<Row> rows) =>
        [.. Spec.Query<Row>().OrderBy(key).ThenBy(r => r.Id).Evaluate(rows).Select(r => r.Id)];

    private static List<int> Linq<TKey>(Expression<Func<Row, TKey>> key, List<Row> rows) =>
        [.. rows.OrderBy(key.Compile()).ThenBy(r => r.Id).Select(r => r.Id)];

    [Fact]
    public void An_Element_Of_An_Array_Through_A_Missing_Link_Should_Be_Null()
    {
        Evaluated(r => r.Owner!.Scores[0], Rows).ShouldBe([1, 3, 2]);
        Evaluated(r => r.Owner!.Scores[0], Rows.Skip(1).ToList()).ShouldBe(Linq(r => r.Owner!.Scores[0], Rows.Skip(1).ToList()));
    }

    [Fact]
    public void The_Length_Of_An_Array_Through_A_Missing_Link_Should_Be_Null() =>
        Evaluated(r => r.Owner!.Scores.Length, Rows).ShouldBe([1, 2, 3]);

    [Fact]
    public void A_Field_Through_A_Missing_Link_Should_Be_Null()
    {
        Evaluated(r => r.Owner!.Field, Rows).ShouldBe([1, 3, 2]);
        Evaluated(r => r.Owner!.Label, Rows).ShouldBe([1, 3, 2]);
    }

    [Fact]
    public void A_Lambda_Given_To_A_Method_Through_A_Missing_Link_Should_Be_Read_As_It_Is() =>
        Evaluated(r => r.Owner!.Tags.Exists(t => t.Length > 1), Rows).ShouldBe([1, 3, 2]);

    [Fact]
    public void A_Try_Block_Should_Be_Read_With_Its_Children()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression<Func<Row, int>> key = Expression.Lambda<Func<Row, int>>(
            Expression.TryCatch(
                Expression.Field(Expression.Property(row, nameof(Row.Owner)), nameof(Owner.Field)),
                Expression.Catch(typeof(NullReferenceException), Expression.Constant(-1))),
            row);

        Evaluated(key, Rows).ShouldBe([1, 3, 2]);
    }

    [Fact]
    public void A_Grouping_Over_Elements_Made_Nullable_Should_Be_Read_As_It_Is() =>
        Evaluated(r => r.Children.Select(c => c.Owner!.Field).GroupBy(f => f).Count(), Parents)
            .ShouldBe(Linq(r => r.Children.Select(c => c.Owner!.Field).GroupBy(f => f).Count(), Parents));

    [Fact]
    public void A_Sequence_Of_Another_Element_Type_Should_Be_Read_As_It_Is() =>
        Evaluated(r => r.Children.Select(c => c.Owner!.Field).Concat(new[] { 0 }).Count(), Parents)
            .ShouldBe(Linq(r => r.Children.Select(c => c.Owner!.Field).Concat(new[] { 0 }).Count(), Parents));

    [Fact]
    public void A_Lambda_Reading_An_Element_Made_Nullable_Should_Read_It_As_Its_Own_Type() =>
        Evaluated(r => r.Children.Select(c => c.Owner!.Field).Count(f => Ones.Exists(one => one == f)), Parents)
            .ShouldBe(Linq(r => r.Children.Select(c => c.Owner!.Field).Count(f => Ones.Exists(one => one == f)), Parents));
}
