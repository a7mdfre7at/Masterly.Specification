using Shouldly;

namespace Masterly.Specification.UnitTests;

public class InMemoryRepositoryCoverageTests
{
    private sealed record Note(string Text);

    private sealed record Item(int Id, string Name);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetByIdAsync_Should_Explain_That_A_Type_Without_Id_Needs_A_Key_Selector()
    {
        InMemoryRepository<Note> repository = new([new Note("a")]);

        var exception = await Should.ThrowAsync<InvalidOperationException>(() => repository.GetByIdAsync(1, Ct));

        exception.Message.ShouldBe("Note has no public Id property. Pass a key selector to the repository to use GetByIdAsync.");
    }

    [Fact]
    public async Task GetByIdAsync_Should_Use_A_Key_Selector_On_A_Type_Without_Id()
    {
        InMemoryRepository<Note> repository = new([new Note("a"), new Note("b")], keySelector: n => n.Text);

        (await repository.GetByIdAsync("b", Ct)).ShouldBe(new Note("b"));
    }

    [Fact]
    public async Task AsAsyncEnumerable_Should_Stop_When_Cancelled_While_Streaming()
    {
        InMemoryRepository<Item> repository = new([new Item(1, "a"), new Item(2, "b"), new Item(3, "c")]);
        using CancellationTokenSource cancellation = new();
        List<int> seen = [];

        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            await foreach (Item item in repository.AsAsyncEnumerable(Spec.Query<Item>().OrderBy(i => i.Id)).WithCancellation(cancellation.Token))
            {
                seen.Add(item.Id);
                await cancellation.CancelAsync();
            }
        });

        seen.ShouldBe([1]);
    }

    [Fact]
    public async Task AsAsyncEnumerable_Should_Allow_Stopping_Early()
    {
        InMemoryRepository<Item> repository = new([new Item(1, "a"), new Item(2, "b"), new Item(3, "c")]);
        List<int> seen = [];

        await foreach (Item item in repository.AsAsyncEnumerable(Spec.Query<Item>().OrderByDescending(i => i.Id)).WithCancellation(Ct))
        {
            seen.Add(item.Id);
            if (seen.Count == 2)
                break;
        }

        seen.ShouldBe([3, 2]);
    }
}
