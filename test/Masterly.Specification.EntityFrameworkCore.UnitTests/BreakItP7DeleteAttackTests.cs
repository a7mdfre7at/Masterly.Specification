using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 7, area delete-and-analysis (a): DeleteAsync / DeleteRangeAsync over entities.
/// </summary>
public sealed class BreakItP7DeleteAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<P7Context> _options;

    public BreakItP7DeleteAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<P7Context>().UseSqlite(_connection).Options;

        using P7Context seed = new(_options);
        seed.Database.EnsureCreated();
        seed.AddRange(new P7Stage { Id = 5, Name = "Five" }, new P7Stage { Id = 6, Name = "Six" });
        seed.AddRange(new P7Job { Id = 1, Title = "J1", StageId = 5 }, new P7Job { Id = 2, Title = "J2", StageId = 5 });
        seed.AddRange(new P7Task { Id = 1, Title = "T1", StageId = 5 }, new P7Task { Id = 2, Title = "T2", StageId = 5 });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<long?> ScalarAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        object? value = await command.ExecuteScalarAsync(Ct);
        return value is null or DBNull ? null : Convert.ToInt64(value);
    }

    // ------------------------------------------------------------------------------------------------------
    // A. The deleted principal lists a tracked dependent that was moved off it (no navigation back to it).
    // ------------------------------------------------------------------------------------------------------

    // Task has no navigation to its stage. Stage 5 is read with its tasks; task 1 is moved to stage 6 through its key
    // and saved on the write context, where it stays tracked. Stage 5, which still lists it, is then deleted.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_Of_A_Principal_That_Still_Lists_A_Tracked_Entity_Moved_Off_It_Should_Keep_That_Entity(bool range)
    {
        P7Stage five;
        await using (P7Context read = new(_options))
            five = await read.Stages.AsNoTracking().Include(s => s.Tasks).SingleAsync(s => s.Id == 5, Ct);

        P7Task task = five.Tasks.Single(t => t.Id == 1);
        task.StageId = 6;

        await using P7Context write = new(_options);
        await new Repository<P7Task>(write).UpdateAsync(task, Ct);
        (await ScalarAsync("select StageId from Tasks where Id = 1")).ShouldBe(6);
        write.Entry(task).State.ShouldBe(EntityState.Unchanged);

        // Task 2 really is on stage 5, and is rightly deleted with it; so that the test is about task 1 only.
        if (range)
            await new Repository<P7Stage>(write).DeleteRangeAsync([five], Ct);
        else
            await new Repository<P7Stage>(write).DeleteAsync(five, Ct);

        (await ScalarAsync("select count(*) from Stages where Id = 5")).ShouldBe(0);
        (await ScalarAsync("select count(*) from Tasks where Id = 1")).ShouldBe(1, "task 1 was on stage 6 when stage 5 was deleted");
        (await ScalarAsync("select StageId from Tasks where Id = 1")).ShouldBe(6);
    }

    // The same with a navigation back: the job is moved to stage 6 through both its key and its navigation.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_Of_A_Principal_That_Still_Lists_A_Tracked_Entity_Moved_To_Another_Principal_Should_Keep_That_Entity(bool range)
    {
        P7Stage five;
        P7Stage six;
        await using (P7Context read = new(_options))
        {
            five = await read.Stages.AsNoTracking().Include(s => s.Jobs).SingleAsync(s => s.Id == 5, Ct);
            six = await read.Stages.AsNoTracking().SingleAsync(s => s.Id == 6, Ct);
        }

        P7Job job = five.Jobs.Single(j => j.Id == 1);
        job.Stage = six;
        job.StageId = 6;

        await using P7Context write = new(_options);
        await new Repository<P7Job>(write).UpdateAsync(job, Ct);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);

        if (range)
            await new Repository<P7Stage>(write).DeleteRangeAsync([five], Ct);
        else
            await new Repository<P7Stage>(write).DeleteAsync(five, Ct);

        (await ScalarAsync("select count(*) from Stages where Id = 5")).ShouldBe(0);
        (await ScalarAsync("select count(*) from Jobs where Id = 1")).ShouldBe(1, "job 1 was on stage 6 when stage 5 was deleted");
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    // ------------------------------------------------------------------------------------------------------
    // B. Deleting a dependent attaches its principal, which still lists a tracked sibling moved off it.
    // ------------------------------------------------------------------------------------------------------

    // Jobs 1 and 2 are read together with their stage, so they share the stage 5 instance, which lists both. Job 1 is
    // moved to stage 6 through its key, with its navigation cleared, and saved. Job 2 is then deleted on the same
    // context, and job 1 is renamed and updated. Job 1 must stay on stage 6: the caller never changed its key again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Delete_Of_An_Entity_Should_Not_Move_A_Tracked_Sibling_Back_Onto_Their_Old_Principal(bool range)
    {
        List<P7Job> jobs;
        await using (P7Context read = new(_options))
            jobs = await read.Jobs.Include(j => j.Stage).OrderBy(j => j.Id).ToListAsync(Ct);

        P7Job one = jobs[0];
        P7Job two = jobs[1];
        one.Stage.ShouldBeSameAs(two.Stage);
        one.StageId = 6;
        one.Stage = null;

        await using P7Context write = new(_options);
        Repository<P7Job> repository = new(write);
        await repository.UpdateAsync(one, Ct);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);

        if (range)
            await repository.DeleteRangeAsync([two], Ct);
        else
            await repository.DeleteAsync(two, Ct);

        (await ScalarAsync("select count(*) from Jobs where Id = 2")).ShouldBe(0);
        string state = $"job 1 is {write.Entry(one).State} with StageId {one.StageId} (original {write.Entry(one).Property(j => j.StageId).OriginalValue}), "
            + $"stored StageId {await ScalarAsync("select StageId from Jobs where Id = 1")}";

        one.Title = "J1 renamed";
        await repository.UpdateAsync(one, Ct);

        (await ScalarAsync("select count(*) from Jobs where Id = 1 and Title = 'J1 renamed'")).ShouldBe(1);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6, "after the delete of job 2, " + state);
    }

    // Control: without the delete of job 2 in between, the rename keeps job 1 on stage 6.
    [Fact]
    public async Task Control_Update_Of_The_Moved_Entity_Twice_Keeps_It_On_Its_New_Principal()
    {
        List<P7Job> jobs;
        await using (P7Context read = new(_options))
            jobs = await read.Jobs.Include(j => j.Stage).OrderBy(j => j.Id).ToListAsync(Ct);

        P7Job one = jobs[0];
        one.StageId = 6;
        one.Stage = null;

        await using P7Context write = new(_options);
        Repository<P7Job> repository = new(write);
        await repository.UpdateAsync(one, Ct);

        one.Title = "J1 renamed";
        await repository.UpdateAsync(one, Ct);

        (await ScalarAsync("select count(*) from Jobs where Id = 1 and Title = 'J1 renamed'")).ShouldBe(1);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    // Outside this area (UpdateAsync): the same control with the navigation left on the stale stage 5 instance.
    [Fact]
    public async Task OutOfArea_Update_Of_The_Moved_Entity_Twice_With_Its_Stale_Navigation_Keeps_It_On_Its_New_Principal()
    {
        List<P7Job> jobs;
        await using (P7Context read = new(_options))
            jobs = await read.Jobs.Include(j => j.Stage).OrderBy(j => j.Id).ToListAsync(Ct);

        P7Job one = jobs[0];
        one.StageId = 6;

        await using P7Context write = new(_options);
        Repository<P7Job> repository = new(write);
        await repository.UpdateAsync(one, Ct);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);

        one.Title = "J1 renamed";
        await repository.UpdateAsync(one, Ct);

        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    // ------------------------------------------------------------------------------------------------------
    // C. A range whose entities share a principal row, read without tracking.
    // ------------------------------------------------------------------------------------------------------

    // The same range, with single deletes for comparison.
    // The context already tracks the principal row as another instance.
    // ------------------------------------------------------------------------------------------------------
    // D. Duplicates in the range.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task DeleteRangeAsync_With_The_Same_Instance_Twice_Should_Delete_It_Once()
    {
        P7Job job;
        await using (P7Context read = new(_options))
            job = await read.Jobs.AsNoTracking().SingleAsync(j => j.Id == 1, Ct);

        await using P7Context write = new(_options);
        (await new Repository<P7Job>(write).DeleteRangeAsync([job, job], Ct)).ShouldBe(1);
        (await ScalarAsync("select count(*) from Jobs")).ShouldBe(1);
        write.Entry(job).State.ShouldBe(EntityState.Detached);
    }

    // Two instances of the same row, and another row before them: what is left on the context after the failure?
    [Fact]
    public async Task DeleteRangeAsync_With_Two_Instances_Of_One_Row_Should_Not_Leave_The_Earlier_Entities_Marked_Deleted()
    {
        P7Job two;
        P7Job first;
        P7Job second;
        await using (P7Context read = new(_options))
        {
            two = await read.Jobs.AsNoTracking().SingleAsync(j => j.Id == 2, Ct);
            first = await read.Jobs.AsNoTracking().SingleAsync(j => j.Id == 1, Ct);
            second = await read.Jobs.AsNoTracking().SingleAsync(j => j.Id == 1, Ct);
        }

        await using P7Context write = new(_options);
        Exception? failure = await Record.ExceptionAsync(() => new Repository<P7Job>(write).DeleteRangeAsync([two, first, second], Ct));

        string state = $"failure: {failure?.GetType().Name}; job 2 is {write.Entry(two).State}, job 1 is {write.Entry(first).State}";
        await new Repository<P7Stage>(write).AddAsync(new P7Stage { Id = 9, Name = "Nine" }, Ct);

        // Either the range is deleted, or it is refused and a later save deletes none of it.
        long? remaining = await ScalarAsync("select count(*) from Jobs");
        TestContext.Current.TestOutputHelper?.WriteLine(state + $"; jobs left after an unrelated save: {remaining}");
        (failure is null ? remaining == 0 : remaining == 2).ShouldBeTrue(state + $"; jobs left after an unrelated save: {remaining}");
    }

    // E. Cost of a range over tracked entities: Remove reads every tracked entry once per entity.
    // The same cost without a clock: every full scan of the change tracker raises DetectingAllChanges.
    [Fact]
    public async Task DeleteRangeAsync_Over_Tracked_Entities_Should_Not_Scan_The_Whole_Change_Tracker_Once_Per_Entity()
    {
        const int count = 500;
        await using (P7Context seed = new(_options))
        {
            seed.AddRange(Enumerable.Range(100, count).Select(i => new P7Job { Id = i, Title = "J", StageId = 6 }));
            await seed.SaveChangesAsync(Ct);
        }

        await using P7Context plain = new(_options);
        List<P7Job> tracked = await plain.Jobs.Where(j => j.Id >= 100 && j.Id < 100 + count / 2).ToListAsync(Ct);
        int plainScans = 0;
        plain.ChangeTracker.DetectingAllChanges += (_, _) => plainScans++;
        plain.Jobs.RemoveRange(tracked);
        (await plain.SaveChangesAsync(Ct)).ShouldBe(count / 2);

        await using P7Context write = new(_options);
        tracked = await write.Jobs.Where(j => j.Id >= 100 + count / 2).ToListAsync(Ct);
        int scans = 0;
        write.ChangeTracker.DetectingAllChanges += (_, _) => scans++;
        (await new Repository<P7Job>(write).DeleteRangeAsync(tracked, Ct)).ShouldBe(count / 2);

        scans.ShouldBeLessThanOrEqualTo(plainScans + 2, $"RemoveRange scanned the change tracker {plainScans} time(s) for {count / 2} entities, DeleteRangeAsync {scans} time(s)");
    }

    public sealed class P7Stage
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<P7Job> Jobs { get; set; } = [];

        public List<P7Task> Tasks { get; set; } = [];
    }

    public sealed class P7Job
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int StageId { get; set; }

        public P7Stage? Stage { get; set; }
    }

    // No navigation to its stage.
    public sealed class P7Task
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int StageId { get; set; }
    }

    public sealed class P7Context(DbContextOptions<P7Context> options) : DbContext(options)
    {
        public DbSet<P7Stage> Stages => Set<P7Stage>();

        public DbSet<P7Job> Jobs => Set<P7Job>();

        public DbSet<P7Task> Tasks => Set<P7Task>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<P7Stage>(stage =>
            {
                stage.ToTable("Stages");
                stage.Property(s => s.Id).ValueGeneratedNever();
                stage.HasMany(s => s.Jobs).WithOne(j => j.Stage).HasForeignKey(j => j.StageId);
                stage.HasMany(s => s.Tasks).WithOne().HasForeignKey(t => t.StageId);
            });
            modelBuilder.Entity<P7Job>(job =>
            {
                job.ToTable("Jobs");
                job.Property(j => j.Id).ValueGeneratedNever();
            });
            modelBuilder.Entity<P7Task>(task =>
            {
                task.ToTable("Tasks");
                task.Property(t => t.Id).ValueGeneratedNever();
            });
        }
    }
}
