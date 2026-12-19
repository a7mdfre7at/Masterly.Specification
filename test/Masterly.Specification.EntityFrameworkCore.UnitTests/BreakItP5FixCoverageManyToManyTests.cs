using Microsoft.Data.Sqlite;
using P5 = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP5QueryP4FixesAttackTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Coverage for the BI-5.22 fix: a join entry created by attaching is kept as stored only when its row exists.
/// </summary>
public sealed class BreakItP5FixCoverageManyToManyTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<P5.P5Context> _options;

    public BreakItP5FixCoverageManyToManyTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<P5.P5Context>().UseSqlite(_connection).Options;

        using P5.P5Context seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new P5.Label { Id = 1, Name = "red" });
        seed.Add(new P5.Post { Id = 1, Title = "Hello" });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    [Fact]
    public async Task UpdateAsync_Should_Insert_A_New_Link_To_A_Tracked_Entity()
    {
        await using (P5.P5Context write = new(_options))
        {
            P5.Label label = await write.Labels.SingleAsync(Ct);
            P5.Post post = new() { Id = 1, Title = "Hello again", Labels = [label] };

            await new Repository<P5.Post>(write).UpdateAsync(post, Ct);
        }

        await using P5.P5Context check = new(_options);
        P5.Post stored = await check.Posts.AsNoTracking().Include(p => p.Labels).SingleAsync(Ct);
        stored.Title.ShouldBe("Hello again");
        stored.Labels.Select(l => l.Id).ShouldBe([1]);
    }
}
