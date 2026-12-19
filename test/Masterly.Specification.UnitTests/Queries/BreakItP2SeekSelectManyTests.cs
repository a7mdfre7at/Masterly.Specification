using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 2 (BI-1.8): a keyset position addresses the parents while paging counts the
/// flattened results, so combining SeekAfter with SelectMany is rejected rather than skipping results.
/// </summary>
public class BreakItP2SeekSelectManyTests
{
    private sealed class Parent
    {
        public int Id { get; init; }

        public List<int> Children { get; init; } = [];
    }

    private static List<Parent> Parents() =>
    [
        new() { Id = 1, Children = [10, 11, 12] },
        new() { Id = 2, Children = [20, 21] },
        new() { Id = 3, Children = [30] }
    ];

    private static QuerySpecification<Parent, int> SeekThenSelectMany() =>
        Spec.Query<Parent>().OrderBy(p => p.Id).Take(2).SeekAfter(1).SelectMany(p => p.Children);

    private static QuerySpecification<Parent, int> SelectManyThenSeek() =>
        Spec.Query<Parent>().OrderBy(p => p.Id).Take(2).SelectMany(p => p.Children).SeekAfter(1);

    private static QuerySpecification<Parent, int> KeysetPageThenSelectMany() =>
        Spec.Query<Parent>().OrderBy(p => p.Id).Page(new KeysetPage(1, 2)).SelectMany(p => p.Children);

    private static QuerySpecification<Parent, int> SelectManyThenKeysetPage() =>
        Spec.Query<Parent>().OrderBy(p => p.Id).SelectMany(p => p.Children).Page(new KeysetPage(1, 2));

    public static TheoryData<string> Orders() =>
        ["SeekThenSelectMany", "SelectManyThenSeek", "KeysetPageThenSelectMany", "SelectManyThenKeysetPage"];

    private static QuerySpecification<Parent, int> Build(string order) => order switch
    {
        "SeekThenSelectMany" => SeekThenSelectMany(),
        "SelectManyThenSeek" => SelectManyThenSeek(),
        "KeysetPageThenSelectMany" => KeysetPageThenSelectMany(),
        _ => SelectManyThenKeysetPage()
    };

    [Theory]
    [MemberData(nameof(Orders))]
    public void In_Memory_Evaluate_Should_Reject_A_Keyset_Position_With_SelectMany(string order)
    {
        QuerySpecification<Parent, int> query = Build(order);

        Should.Throw<InvalidOperationException>(() => query.Evaluate(Parents()).ToList())
            .Message.ShouldContain("SelectMany");
        Should.Throw<InvalidOperationException>(() => query.Apply(Parents()).ToList())
            .Message.ShouldContain("SelectMany");
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void Queryable_Apply_Should_Reject_A_Keyset_Position_With_SelectMany(string order)
    {
        QuerySpecification<Parent, int> query = Build(order);

        Should.Throw<InvalidOperationException>(() => query.Apply(Parents().AsQueryable()).ToList())
            .Message.ShouldContain("SelectMany");
        Should.Throw<InvalidOperationException>(() => QueryEvaluator.Default.Evaluate(Parents().AsQueryable(), query).ToList())
            .Message.ShouldContain("SelectMany");
    }

    [Theory]
    [MemberData(nameof(Orders))]
    public void ToPagedResult_Should_Reject_A_Keyset_Position_With_SelectMany(string order)
    {
        QuerySpecification<Parent, int> query = Build(order);

        Should.Throw<InvalidOperationException>(() => query.ToPagedResult(Parents().AsQueryable()))
            .Message.ShouldContain("SelectMany");
    }

    [Fact]
    public async Task InMemoryRepository_Should_Reject_A_Keyset_Position_With_SelectMany()
    {
        InMemoryRepository<Parent> repository = new(Parents());

        await Should.ThrowAsync<InvalidOperationException>(
            () => repository.ListAsync(SeekThenSelectMany(), TestContext.Current.CancellationToken));
        await Should.ThrowAsync<InvalidOperationException>(
            () => repository.PageAsync(SelectManyThenSeek(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_Seek_Set_Through_The_Unprojected_View_Should_Still_Be_Rejected()
    {
        QuerySpecification<Parent> parents = Spec.Query<Parent>().OrderBy(p => p.Id).Take(2);
        QuerySpecification<Parent, int> children = parents.SelectMany(p => p.Children);

        parents.SeekAfter(1);

        Should.Throw<InvalidOperationException>(() => children.Evaluate(Parents()).ToList());
        Should.Throw<InvalidOperationException>(() => children.Apply(Parents().AsQueryable()).ToList());
    }

    [Fact]
    public void Offset_Paging_With_SelectMany_Should_Keep_Working()
    {
        QuerySpecification<Parent, int> query = Spec.Query<Parent>().OrderBy(p => p.Id).Skip(2).Take(2).SelectMany(p => p.Children);

        query.Evaluate(Parents()).ShouldBe([12, 20]);
        query.Apply(Parents().AsQueryable()).ShouldBe([12, 20]);
    }
}
