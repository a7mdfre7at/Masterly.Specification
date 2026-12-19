using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 1, area query-and-repositories: the in-memory repository. A failing test is a defect.
/// </summary>
public class BreakItP1InMemoryRepositoryTests
{
    private sealed class Contact
    {
        public int Id { get; init; }
        public string? Email { get; init; }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_Delete_That_Fails_Should_Leave_The_Repository_As_It_Was()
    {
        InMemoryRepository<Contact> repository = new(
        [
            new() { Id = 1, Email = "old@example.com" },
            new() { Id = 2, Email = "keep@example.com" },
            new() { Id = 3, Email = null }
        ]);

        // Contact 3 has no email, so the filter throws when it reaches it.
        QuerySpecification<Contact> oldContacts = Spec.Query<Contact>().Where(c => c.Email!.StartsWith("old"));

        await Should.ThrowAsync<NullReferenceException>(() => repository.DeleteRangeAsync(oldContacts, Ct));

        // The delete failed. Nothing it did not match may have changed, and no entity may appear twice.
        (await repository.ListAsync(Ct)).Select(c => c.Id).ShouldBe([1, 2, 3]);
    }
}
