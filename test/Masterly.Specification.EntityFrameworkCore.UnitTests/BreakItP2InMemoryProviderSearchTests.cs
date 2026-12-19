namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2: a literal search on the Entity Framework in-memory provider against the
/// library's own matcher. A failing test is a defect.
/// </summary>
public sealed class BreakItP2InMemoryProviderSearchTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Repository(ShopContext context) : RepositoryBase<Customer>(context);

    private static async Task<ShopContext> Seeded(params string[] names)
    {
        DbContextOptions<ShopContext> options = new DbContextOptionsBuilder<ShopContext>()
            .UseInMemoryDatabase($"breakit_p2_query_repository_fixes_a-{Guid.NewGuid()}")
            .Options;

        ShopContext context = new(options);
        context.Customers.AddRange(names.Select(name => new Customer { Name = name }));
        await context.SaveChangesAsync(Ct);
        context.ChangeTracker.Clear();

        return context;
    }

    [Theory]
    [InlineData("a.c")]
    [InlineData("a?c")]
    [InlineData("a+c")]
    [InlineData("a*c")]
    [InlineData("a|c")]
    [InlineData("a$c")]
    [InlineData("a^c")]
    [InlineData("a[c")]
    [InlineData("a(c")]
    [InlineData("a)c")]
    [InlineData("a{c")]
    [InlineData("a\\c")]
    [InlineData("a%c")]
    [InlineData("a_c")]
    public async Task SearchFor_Should_Match_The_Literal_Text_On_The_In_Memory_Provider(string term)
    {
        string[] names = ["abc", "ac", "aac", "c", "a", term, $"x{term}y", "a.c", "a\\c", "a\\.c"];
        await using ShopContext context = await Seeded(names);

        QuerySpecification<Customer> query = Spec.Query<Customer>().SearchFor(term, c => c.Name).OrderBy(c => c.Id);

        // The library's own matcher is the reference: it is what InMemoryRepository and Evaluate use.
        List<string> expected = query.Evaluate(names.Select(name => new Customer { Name = name })).Select(c => c.Name).ToList();
        expected.ShouldBe(names.Where(name => name.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList());

        List<string> fromProvider = (await new Repository(context).ListAsync(query, Ct)).Select(c => c.Name).ToList();

        fromProvider.ShouldBe(expected);
    }

    [Fact]
    public async Task DeleteRangeAsync_By_Search_Should_Remove_Only_The_Literal_Matches_On_The_In_Memory_Provider()
    {
        await using ShopContext context = await Seeded("abc", "ac", "keep me", "a|c");
        IRepository<Customer> customers = new Repository(context);

        // RepositoryBase.DeleteRangeAsync has a branch of its own for a provider that is not relational.
        int deleted = await customers.DeleteRangeAsync(Spec.Query<Customer>().SearchFor("a|c", c => c.Name), Ct);

        (await customers.ListAsync(Ct)).Select(c => c.Name).ShouldBe(["abc", "ac", "keep me"]);
        deleted.ShouldBe(1);
    }
}
