using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 1, area query-and-repositories, in-memory path. A failing test is a defect.
/// </summary>
public class BreakItP1QueryTests
{
    private sealed class Player
    {
        public int Id { get; init; }
        public required string Name { get; init; }
        public int? Rank { get; init; }
        public List<string> Badges { get; init; } = [];
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Rank is unique: 3, 2, 1 and one player without a rank.
    private static List<Player> Players() =>
    [
        new() { Id = 1, Name = "Ann", Rank = 2, Badges = ["a1", "a2"] },
        new() { Id = 2, Name = "Ben", Rank = null, Badges = ["b1"] },
        new() { Id = 3, Name = "Cid", Rank = 3, Badges = ["c1"] },
        new() { Id = 4, Name = "Dot", Rank = 1 }
    ];

    [Fact]
    public void Keyset_Paging_Over_A_Nullable_Key_Should_Return_Every_Item_Once()
    {
        List<Player> players = Players();
        List<string> seen = [];
        int? after = null;

        for (int guard = 0; guard < 10; guard++)
        {
            QuerySpecification<Player> page = Spec.Query<Player>().OrderByDescending(p => p.Rank).Take(2);
            if (after is { } key)
                page.SeekAfter(key);

            List<Player> items = [.. page.Evaluate(players)];
            if (items.Count == 0)
                break;

            seen.AddRange(items.Select(p => p.Name));
            after = items[^1].Rank;
            if (after is null)
                break;
        }

        // Unpaged, the same ordering returns all four.
        Spec.Query<Player>().OrderByDescending(p => p.Rank).Evaluate(players).Select(p => p.Name)
            .ShouldBe(["Cid", "Ann", "Dot", "Ben"]);

        seen.ShouldBe(["Cid", "Ann", "Dot", "Ben"]);
    }

    [Fact]
    public void Page_With_A_First_Keyset_Page_Should_Return_The_First_Items()
    {
        List<Player> players = Players();
        QuerySpecification<Player> query = Spec.Query<Player>().OrderBy(p => p.Id);

        query.Page(new KeysetPage(After: 2, Size: 2)).Evaluate(players).Select(p => p.Id).ShouldBe([3, 4]);
        query.Page(new KeysetPage(After: null, Size: 2)).Evaluate(players).Select(p => p.Id).ShouldBe([1, 2]);
    }

    [Fact]
    public void Page_Should_Not_Combine_An_Earlier_Offset_With_A_Keyset_Position()
    {
        List<Player> players = Players();
        QuerySpecification<Player> query = Spec.Query<Player>().OrderBy(p => p.Id);

        query.Page(new OffsetPage(Number: 2, Size: 1)).Evaluate(players).Select(p => p.Id).ShouldBe([2]);
        query.Page(new KeysetPage(After: 2, Size: 1)).Evaluate(players).Select(p => p.Id).ShouldBe([3]);
    }

    [Fact]
    public void A_Page_Far_Past_The_End_Should_Be_Empty()
    {
        QuerySpecification<Player> query = Spec.Query<Player>().OrderBy(p => p.Id).Page(214_748_366, 10);

        query.Evaluate(Players()).ShouldBeEmpty();
    }

    [Fact]
    public void ToPagedResult_Should_Post_Process_A_Queryable_As_It_Does_A_List()
    {
        List<Player> players = Players();
        QuerySpecification<Player> query = Spec.Query<Player>()
            .OrderBy(p => p.Id)
            .PostProcess(items => items.Where(p => p.Rank is not null));

        query.ToPagedResult(players).Items.Select(p => p.Id).ShouldBe([1, 3, 4]);
        query.ToPagedResult(players.AsQueryable()).Items.Select(p => p.Id).ShouldBe([1, 3, 4]);
    }

    [Fact]
    public async Task InMemoryRepository_PageAsync_Should_Post_Process_Projected_Results_As_ListAsync_Does()
    {
        InMemoryRepository<Player> repository = new(Players());
        QuerySpecification<Player, string> query = Spec.Query<Player>()
            .OrderBy(p => p.Id)
            .Select(p => p.Name)
            .PostProcessResults(names => names.Where(name => name.StartsWith('A')));

        (await repository.ListAsync(query, Ct)).ShouldBe(["Ann"]);
        (await repository.PageAsync(query, Ct)).Items.ShouldBe(["Ann"]);
    }

    [Fact]
    public async Task PageAsync_With_Take_Zero_Should_Return_An_Empty_Page_With_The_Total()
    {
        InMemoryRepository<Player> repository = new(Players());

        PagedResult<Player> page = await repository.PageAsync(Spec.Query<Player>().Take(0), Ct);

        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(4);
    }

    [Fact]
    public void A_Keyset_Page_Past_The_End_Should_Not_Claim_A_Next_Page()
    {
        PagedResult<Player> page = Spec.Query<Player>().OrderBy(p => p.Id)
            .Page(new KeysetPage(After: 4, Size: 2))
            .ToPagedResult(Players());

        page.Items.ShouldBeEmpty();
        page.HasNextPage.ShouldBeFalse();
    }
}
