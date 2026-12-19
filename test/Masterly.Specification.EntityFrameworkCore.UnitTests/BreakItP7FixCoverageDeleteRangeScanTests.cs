using Microsoft.Data.Sqlite;
using static Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP7DeleteAttackTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// BI-7.28, the shape next to the regression test: a range of detached entities is attached and deleted with one scan of
/// the change tracker, not one per entity.
/// </summary>
public sealed class BreakItP7FixCoverageDeleteRangeScanTests : IDisposable
{
    private const int Count = 250;

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<P7Context> _options;

    public BreakItP7FixCoverageDeleteRangeScanTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<P7Context>().UseSqlite(_connection).Options;

        using P7Context seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new P7Stage { Id = 6, Name = "Six" });
        seed.AddRange(Enumerable.Range(100, Count).Select(i => new P7Job { Id = i, Title = "J", StageId = 6 }));
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    [Fact]
    public async Task DeleteRangeAsync_Over_Detached_Entities_Should_Scan_The_Change_Tracker_Once()
    {
        List<P7Job> jobs;
        await using (P7Context read = new(_options))
            jobs = await read.Jobs.AsNoTracking().ToListAsync(Ct);

        await using P7Context write = new(_options);
        int scans = 0;
        write.ChangeTracker.DetectingAllChanges += (_, _) => scans++;
        (await new Repository<P7Job>(write).DeleteRangeAsync(jobs, Ct)).ShouldBe(Count);

        scans.ShouldBeLessThanOrEqualTo(2);
        (await write.Jobs.CountAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task DeleteRangeAsync_Over_Tracked_And_Detached_Entities_Should_Delete_Them_All_With_One_Scan()
    {
        List<P7Job> detached;
        await using (P7Context read = new(_options))
            detached = await read.Jobs.AsNoTracking().Where(j => j.Id % 2 == 0).ToListAsync(Ct);

        await using P7Context write = new(_options);
        List<P7Job> tracked = await write.Jobs.Where(j => j.Id % 2 == 1).ToListAsync(Ct);
        int scans = 0;
        write.ChangeTracker.DetectingAllChanges += (_, _) => scans++;
        (await new Repository<P7Job>(write).DeleteRangeAsync(tracked.Zip(detached, (t, d) => new[] { t, d }).SelectMany(p => p), Ct)).ShouldBe(Count);

        scans.ShouldBeLessThanOrEqualTo(2);
        (await write.Jobs.CountAsync(Ct)).ShouldBe(0);
    }

    // The tracked job still points to stage 7 but was moved to stage 6. Attaching stage 7 sets its key back to 7; the
    // second stage of the range is attached before that key is put back, and the job must still not be deleted.
    [Fact]
    public async Task DeleteRangeAsync_Over_Detached_Principals_Should_Keep_A_Tracked_Entity_Moved_Off_The_First()
    {
        await using (P7Context seed = new(_options))
        {
            seed.AddRange(new P7Stage { Id = 7, Name = "Seven" }, new P7Stage { Id = 8, Name = "Eight" });
            seed.Add(new P7Job { Id = 400, Title = "Moved", StageId = 7 });
            await seed.SaveChangesAsync(Ct);
        }

        P7Job job;
        List<P7Stage> stages;
        await using (P7Context read = new(_options))
        {
            job = await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(j => j.Id == 400, Ct);
            stages = await read.Stages.AsNoTracking().Where(s => s.Id == 8).ToListAsync(Ct);
        }

        job.StageId = 6;
        await using P7Context write = new(_options);
        await new Repository<P7Job>(write).UpdateAsync(job, Ct);

        (await new Repository<P7Stage>(write).DeleteRangeAsync([job.Stage!, .. stages], Ct)).ShouldBe(2);

        write.Entry(job).Property(j => j.StageId).CurrentValue.ShouldBe(6);
        await using P7Context check = new(_options);
        (await check.Jobs.SingleAsync(j => j.Id == 400, Ct)).StageId.ShouldBe(6);
        (await check.Stages.Select(s => s.Id).ToListAsync(Ct)).ShouldBe([6]);
    }
}
