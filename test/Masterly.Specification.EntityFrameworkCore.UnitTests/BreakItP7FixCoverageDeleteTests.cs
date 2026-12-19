using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Coverage and neighbouring shapes for the BI-7.2, BI-7.3 and OUT-1 fixes: a delete tracks the entity with what it
/// deletes, never its principals, and an update does not take a navigation it already kept the key over as changed.
/// </summary>
public sealed class BreakItP7FixCoverageDeleteTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<DeleteContext> _sqlite;
    private readonly DbContextOptions<DeleteContext> _memory;

    public BreakItP7FixCoverageDeleteTests()
    {
        _connection.Open();
        _sqlite = new DbContextOptionsBuilder<DeleteContext>().UseSqlite(_connection).Options;
        _memory = new DbContextOptionsBuilder<DeleteContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        foreach (DbContextOptions<DeleteContext> options in new[] { _sqlite, _memory })
        {
            using DeleteContext seed = new(options);
            seed.Database.EnsureCreated();
            seed.AddRange(new Stage { Id = 5, Name = "Five" }, new Stage { Id = 6, Name = "Six" });
            seed.AddRange(new Job { Id = 1, Title = "J1", StageId = 5 }, new Job { Id = 2, Title = "J2", StageId = 5 });
            seed.Add(new SubJob { Id = 1, JobId = 2 });
            seed.AddRange(new Note { Id = 1, StageId = 5 }, new Note { Id = 2, StageId = 5 });
            seed.Add(new Memo { Id = 1, StageId = 5 });
            seed.Add(new Detail { Id = 1, StageId = 5 });
            seed.Add(new Tag { Id = 1, Name = "red", Items = [new TagItem { Id = 1 }] });
            seed.Add(new Country { Id = 7, Name = "Seven" });
            seed.Add(new Country { Id = 8, Name = "Eight" });
            seed.Add(new Order { Id = 1, Address = new Address { Street = "Main", CountryId = 7 } });
            seed.SaveChanges();
            seed.Stages.Include(s => s.Tags).Single(s => s.Id == 5).Tags.Add(seed.Tags.Single());
            seed.Stages.Include(s => s.Tags).Single(s => s.Id == 6).Tags.Add(seed.Tags.Single());
            seed.SaveChanges();
        }
    }

    public static TheoryData<bool> Providers => [true, false];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private DbContextOptions<DeleteContext> Options(bool sqlite) => sqlite ? _sqlite : _memory;

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<Stage> ReadStageAsync(bool sqlite, int id = 5)
    {
        await using DeleteContext read = new(Options(sqlite));
        return await read.Stages.AsNoTracking()
            .Include(s => s.Jobs).ThenInclude(j => j.SubJobs)
            .Include(s => s.Notes).Include(s => s.Memos).Include(s => s.Detail).Include(s => s.Tags).ThenInclude(t => t.Items)
            .SingleAsync(s => s.Id == id, Ct);
    }

    private async Task SaveAsync<T>(bool sqlite, T entity)
        where T : class
    {
        await using DeleteContext write = new(Options(sqlite));
        await new Repository<T>(write).UpdateAsync(entity, Ct);
    }

    // ------------------------------------------------------------------------------------------------------
    // Delete: what deleting a principal reaches.
    // ------------------------------------------------------------------------------------------------------

    // Job 1 was moved to stage 6 and saved through another context, so the context deleting stage 5 does not track it.
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task DeleteAsync_Of_A_Principal_Should_Keep_A_Detached_Entity_It_Still_Lists_That_Was_Moved_Off_It(bool sqlite)
    {
        Stage five = await ReadStageAsync(sqlite);
        Job one = five.Jobs.Single(j => j.Id == 1);
        one.StageId = 6;
        await SaveAsync(sqlite, one);

        await using (DeleteContext write = new(Options(sqlite)))
            await new Repository<Stage>(write).DeleteAsync(five, Ct);

        await using DeleteContext check = new(Options(sqlite));
        (await check.Stages.AnyAsync(s => s.Id == 5, Ct)).ShouldBeFalse();
        (await check.Jobs.AsNoTracking().SingleAsync(Ct)).StageId.ShouldBe(6);
        (await check.SubJobs.AnyAsync(Ct)).ShouldBeFalse();
    }

    // Note 1's optional key was cleared and saved; deleting its old stage, which deletes its notes, must not delete it.
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task DeleteAsync_Of_A_Principal_Should_Keep_A_Listed_Entity_Whose_Optional_Key_Was_Cleared(bool sqlite)
    {
        Stage five = await ReadStageAsync(sqlite);
        Note one = five.Notes.Single(n => n.Id == 1);
        one.StageId = null;
        await SaveAsync(sqlite, one);

        await using (DeleteContext write = new(Options(sqlite)))
            await new Repository<Stage>(write).DeleteAsync(five, Ct);

        await using DeleteContext check = new(Options(sqlite));
        (await check.Notes.AsNoTracking().SingleAsync(Ct)).ShouldSatisfyAllConditions(n => n.Id.ShouldBe(1), n => n.StageId.ShouldBeNull());
    }

    // The dependents a principal lists are still attached: the context deletes them, or sets their keys to null, even
    // where the database does not (the in-memory provider, or ClientSetNull on SQLite).
    [Theory]
    [MemberData(nameof(Providers))]
    public async Task DeleteAsync_Of_A_Principal_Should_Delete_Or_Release_What_It_Lists(bool sqlite)
    {
        Stage five = await ReadStageAsync(sqlite);

        await using (DeleteContext write = new(Options(sqlite)))
            await new Repository<Stage>(write).DeleteAsync(five, Ct);

        await using DeleteContext check = new(Options(sqlite));
        (await check.Jobs.AnyAsync(Ct)).ShouldBeFalse();
        (await check.SubJobs.AnyAsync(Ct)).ShouldBeFalse();
        (await check.Notes.AnyAsync(Ct)).ShouldBeFalse();
        (await check.Details.AnyAsync(Ct)).ShouldBeFalse();
        (await check.Memos.AsNoTracking().SingleAsync(Ct)).StageId.ShouldBeNull();
        Stage six = await check.Stages.AsNoTracking().Include(s => s.Tags).SingleAsync(Ct);
        six.Tags.Select(t => t.Id).ShouldBe([1]);
        (await check.Set<Dictionary<string, object>>("StageTag").CountAsync(Ct)).ShouldBe(1);
    }

    // The other side of a many-to-many navigation is attached for its link only, not with what it lists in turn.
    [Fact]
    public async Task DeleteAsync_Should_Not_Attach_What_The_Other_Side_Of_A_Many_To_Many_Navigation_Lists()
    {
        Stage five = await ReadStageAsync(true);

        await using DeleteContext write = new(_sqlite);
        await new Repository<Stage>(write).DeleteAsync(five, Ct);

        Tag tag = five.Tags.Single();
        write.Entry(tag).State.ShouldBe(EntityState.Unchanged);
        write.Entry(tag.Items.Single()).State.ShouldBe(EntityState.Detached);
    }

    // A dependent built by hand, whose key was never set, belongs to the principal that lists it.
    [Fact]
    public async Task DeleteAsync_Of_A_Principal_Built_By_Hand_Should_Delete_The_Dependents_It_Lists()
    {
        await using (DeleteContext write = new(_memory))
            await new Repository<Stage>(write).DeleteAsync(new Stage { Id = 5, Jobs = [new Job { Id = 1 }, new Job { Id = 2 }] }, Ct);

        await using DeleteContext check = new(_memory);
        (await check.Jobs.AnyAsync(Ct)).ShouldBeFalse();
    }

    // An entity whose generated key is not set is not stored: nothing is deleted and nothing stays tracked.
    [Fact]
    public async Task DeleteAsync_Of_An_Entity_Without_Its_Key_Should_Delete_Nothing()
    {
        await using DeleteContext write = new(_sqlite);
        Country country = new() { Name = "New" };

        (await new Repository<Country>(write).DeleteAsync(country, Ct)).ShouldBe(0);
        write.ChangeTracker.Entries().ShouldBeEmpty();
    }

    // An entity added on the context that the deleted principal lists keeps the key it was added with.
    [Fact]
    public async Task DeleteAsync_Of_A_Principal_Should_Not_Move_An_Added_Entity_It_Lists_Onto_It()
    {
        Stage five = await ReadStageAsync(true);
        Job added = new() { Id = 3, Title = "J3", StageId = 6 };
        five.Jobs.Add(added);

        await using DeleteContext write = new(_sqlite);
        write.Add(added);
        await new Repository<Stage>(write).DeleteAsync(five, Ct);

        await using DeleteContext check = new(_sqlite);
        (await check.Jobs.AsNoTracking().SingleAsync(Ct)).ShouldSatisfyAllConditions(j => j.Id.ShouldBe(3), j => j.StageId.ShouldBe(6));
    }

    // ------------------------------------------------------------------------------------------------------
    // Delete: a deleted entity leaves the principals it points to, as a tracked principal's navigations would.
    // ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task DeleteAsync_Of_Dependents_Then_Of_Their_Principal_Should_Delete_Them_All(bool sqlite, bool sameContext)
    {
        Stage five = await ReadStageAsync(sqlite);
        await using DeleteContext first = new(Options(sqlite));
        await new Repository<Job>(first).DeleteAsync(five.Jobs[0], Ct);
        await new Repository<Detail>(first).DeleteAsync(five.Detail!, Ct);

        five.Jobs.Select(j => j.Id).ShouldBe([2]);
        five.Detail.ShouldBeNull();

        await using DeleteContext second = new(Options(sqlite));
        await new Repository<Stage>(sameContext ? first : second).DeleteAsync(five, Ct);

        await using DeleteContext check = new(Options(sqlite));
        (await check.Stages.AnyAsync(s => s.Id == 5, Ct)).ShouldBeFalse();
        (await check.Jobs.AnyAsync(Ct)).ShouldBeFalse();
    }

    // A principal the context tracks loses the entity through Entity Framework itself.
    [Fact]
    public async Task DeleteAsync_Should_Leave_A_Tracked_Principal_To_The_Context()
    {
        await using DeleteContext write = new(_sqlite);
        Stage five = await write.Stages.Include(s => s.Jobs).Include(s => s.Detail).SingleAsync(s => s.Id == 5, Ct);
        Job one;
        Detail detail;
        await using (DeleteContext read = new(_sqlite))
        {
            one = await read.Jobs.AsNoTracking().SingleAsync(j => j.Id == 1, Ct);
            detail = await read.Details.AsNoTracking().SingleAsync(Ct);
        }

        one.Stage = five;
        await new Repository<Job>(write).DeleteAsync(write.Jobs.Local.Single(j => j.Id == 1), Ct);
        await new Repository<Detail>(write).DeleteAsync(write.Details.Local.Single(), Ct);

        five.Jobs.Select(j => j.Id).ShouldBe([2]);
        five.Detail.ShouldBeNull();
    }

    // A one-to-one principal that points to another instance keeps it.
    [Fact]
    public async Task DeleteAsync_Should_Not_Clear_A_Principal_Reference_To_Another_Instance()
    {
        Stage five = await ReadStageAsync(true);
        Detail detail = five.Detail!;
        Detail other = new() { Id = 1, StageId = 5 };
        five.Detail = other;

        await using DeleteContext write = new(_sqlite);
        await new Repository<Detail>(write).DeleteAsync(detail, Ct);

        five.Detail.ShouldBeSameAs(other);
    }

    // ------------------------------------------------------------------------------------------------------
    // Delete: a range of detached entities that hold separate instances of one principal (BI-7.2 low finding).
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task DeleteRangeAsync_Of_Entities_Read_Without_Tracking_With_The_Principal_They_Share_Should_Delete_Them()
    {
        List<Job> jobs;
        await using (DeleteContext read = new(_sqlite))
            jobs = await read.Jobs.AsNoTracking().Include(j => j.Stage).OrderBy(j => j.Id).ToListAsync(Ct);

        jobs[0].Stage.ShouldNotBeSameAs(jobs[1].Stage);

        await using DeleteContext write = new(_sqlite);
        (await new Repository<Job>(write).DeleteRangeAsync(jobs, Ct)).ShouldBeGreaterThanOrEqualTo(2);

        (await write.Jobs.AnyAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task DeleteAsync_One_By_One_Of_Entities_Read_Without_Tracking_With_The_Principal_They_Share_Should_Delete_Them()
    {
        List<Job> jobs;
        await using (DeleteContext read = new(_sqlite))
            jobs = await read.Jobs.AsNoTracking().Include(j => j.Stage).OrderBy(j => j.Id).ToListAsync(Ct);

        await using DeleteContext write = new(_sqlite);
        Repository<Job> repository = new(write);
        await repository.DeleteAsync(jobs[0], Ct);
        await repository.DeleteAsync(jobs[1], Ct);

        (await write.Jobs.AnyAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task DeleteRangeAsync_Of_An_Entity_Read_With_Its_Principal_Should_Not_Fail_When_The_Context_Tracks_That_Principal()
    {
        Job job;
        await using (DeleteContext read = new(_sqlite))
            job = await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(j => j.Id == 1, Ct);

        await using DeleteContext write = new(_sqlite);
        Stage tracked = await write.Stages.SingleAsync(s => s.Id == 5, Ct);

        await new Repository<Job>(write).DeleteRangeAsync([job], Ct);

        (await write.Jobs.AnyAsync(j => j.Id == 1, Ct)).ShouldBeFalse();
        tracked.Name.ShouldBe("Five");
    }

    // ------------------------------------------------------------------------------------------------------
    // Update: a navigation the key was kept over is not taken as changed by a later update (OUT-1).
    // ------------------------------------------------------------------------------------------------------

    private async Task<Job> ReadJobAsync(int id = 1)
    {
        await using DeleteContext read = new(_sqlite);
        return await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(j => j.Id == id, Ct);
    }

    private async Task<long> StageOfJobAsync(int id = 1)
    {
        await using DeleteContext check = new(_sqlite);
        return (await check.Jobs.AsNoTracking().SingleAsync(j => j.Id == id, Ct)).StageId;
    }

    // Each update on a context of its own, as ContextFactoryRepositoryBase does.
    [Fact]
    public async Task UpdateAsync_Twice_On_Separate_Contexts_With_The_Stale_Navigation_Should_Keep_The_Key()
    {
        Job one = await ReadJobAsync();
        one.StageId = 6;
        await SaveAsync(true, one);

        one.Title = "J1 renamed";
        await SaveAsync(true, one);

        (await StageOfJobAsync()).ShouldBe(6);
    }

    // The navigation decides again once it points to another instance, even one of the same row.
    [Fact]
    public async Task UpdateAsync_After_The_Key_Was_Kept_Should_Save_A_Navigation_Moved_To_Another_Instance()
    {
        Job one = await ReadJobAsync();
        one.StageId = 6;
        await SaveAsync(true, one);

        one.Stage = (await ReadJobAsync(2)).Stage;
        await SaveAsync(true, one);

        (await StageOfJobAsync()).ShouldBe(5);
    }

    // A navigation cleared and set again to the old instance is a change too.
    [Fact]
    public async Task UpdateAsync_After_The_Key_Was_Kept_Should_Save_The_Navigation_Cleared_And_Set_Again()
    {
        Job one = await ReadJobAsync();
        Stage five = one.Stage!;
        one.StageId = 6;
        await SaveAsync(true, one);

        one.Stage = null;
        await SaveAsync(true, one);
        (await StageOfJobAsync()).ShouldBe(6);

        one.Stage = five;
        await SaveAsync(true, one);
        (await StageOfJobAsync()).ShouldBe(5);
    }

    // The navigation was cleared and the key set; the context tracks the old principal, which still lists the entity.
    [Fact]
    public async Task UpdateAsync_Should_Keep_The_Key_When_A_Tracked_Principal_Still_Lists_The_Entity_Without_A_Navigation()
    {
        Job one = await ReadJobAsync();
        Stage five = one.Stage!;
        five.Jobs.ShouldContain(one);
        one.StageId = 6;
        one.Stage = null;

        await using DeleteContext write = new(_sqlite);
        await new Repository<Stage>(write).UpdateAsync(five, Ct);
        await new Repository<Job>(write).UpdateAsync(one, Ct);

        (await StageOfJobAsync()).ShouldBe(6);
        five.Jobs.ShouldNotContain(one);
    }

    // An entity built by hand without its key or navigation, that a tracked principal lists, still takes that principal.
    [Fact]
    public async Task UpdateAsync_Of_An_Entity_Without_Its_Key_Should_Take_The_Tracked_Principal_That_Lists_It()
    {
        await using DeleteContext write = new(_sqlite);
        Stage five = await write.Stages.SingleAsync(s => s.Id == 5, Ct);
        Job one = new() { Id = 1, Title = "J1 rebuilt" };
        five.Jobs.Add(one);

        await new Repository<Job>(write).UpdateAsync(one, Ct);

        (await StageOfJobAsync()).ShouldBe(5);
        one.Stage.ShouldBeSameAs(five);
    }

    // The same with an owned entity's foreign key, updated twice on one context and on separate contexts.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateAsync_Twice_Of_An_Owned_Key_With_The_Stale_Navigation_Should_Keep_The_Key(bool sameContext)
    {
        Order order;
        await using (DeleteContext read = new(_sqlite))
            order = await read.Orders.AsNoTracking().Include(o => o.Address.Country).SingleAsync(Ct);

        order.Address.CountryId = 8;
        await using DeleteContext write = new(_sqlite);
        await new Repository<Order>(write).UpdateAsync(order, Ct);

        order.Address.Street = "High";
        if (sameContext)
            await new Repository<Order>(write).UpdateAsync(order, Ct);
        else
            await SaveAsync(true, order);

        await using DeleteContext check = new(_sqlite);
        (await check.Orders.AsNoTracking().SingleAsync(Ct)).Address.ShouldSatisfyAllConditions(
            a => a.Street.ShouldBe("High"), a => a.CountryId.ShouldBe(8));
    }

    public sealed class Stage
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Job> Jobs { get; set; } = [];

        public List<Note> Notes { get; set; } = [];

        public List<Memo> Memos { get; set; } = [];

        public Detail? Detail { get; set; }

        public List<Tag> Tags { get; set; } = [];
    }

    public sealed class Job
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int StageId { get; set; }

        public Stage? Stage { get; set; }

        public List<SubJob> SubJobs { get; set; } = [];
    }

    public sealed class SubJob
    {
        public int Id { get; set; }

        public int JobId { get; set; }
    }

    // Optional, and deleted with its stage.
    public sealed class Note
    {
        public int Id { get; set; }

        public int? StageId { get; set; }
    }

    // Optional, and released by its stage (ClientSetNull).
    public sealed class Memo
    {
        public int Id { get; set; }

        public int? StageId { get; set; }
    }

    public sealed class Detail
    {
        public int Id { get; set; }

        public int StageId { get; set; }

        public Stage? Stage { get; set; }
    }

    public sealed class Tag
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Stage> Stages { get; set; } = [];

        public List<TagItem> Items { get; set; } = [];
    }

    public sealed class TagItem
    {
        public int Id { get; set; }

        public int TagId { get; set; }
    }

    public sealed class Country
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Order
    {
        public int Id { get; set; }

        public Address Address { get; set; } = new();
    }

    public sealed class Address
    {
        public string Street { get; set; } = "";

        public int CountryId { get; set; }

        public Country? Country { get; set; }
    }

    public sealed class DeleteContext(DbContextOptions<DeleteContext> options) : DbContext(options)
    {
        public DbSet<Stage> Stages => Set<Stage>();

        public DbSet<Job> Jobs => Set<Job>();

        public DbSet<SubJob> SubJobs => Set<SubJob>();

        public DbSet<Note> Notes => Set<Note>();

        public DbSet<Memo> Memos => Set<Memo>();

        public DbSet<Detail> Details => Set<Detail>();

        public DbSet<Tag> Tags => Set<Tag>();

        public DbSet<Order> Orders => Set<Order>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Stage>(stage =>
            {
                stage.Property(s => s.Id).ValueGeneratedNever();
                stage.HasMany(s => s.Jobs).WithOne(j => j.Stage).HasForeignKey(j => j.StageId);
                stage.HasMany(s => s.Notes).WithOne().HasForeignKey(n => n.StageId).OnDelete(DeleteBehavior.Cascade);
                stage.HasMany(s => s.Memos).WithOne().HasForeignKey(m => m.StageId);
                stage.HasOne(s => s.Detail).WithOne(d => d.Stage).HasForeignKey<Detail>(d => d.StageId);
                stage.HasMany(s => s.Tags).WithMany(t => t.Stages).UsingEntity("StageTag");
            });
            modelBuilder.Entity<Job>().Property(j => j.Id).ValueGeneratedNever();
            modelBuilder.Entity<Job>().HasMany(j => j.SubJobs).WithOne().HasForeignKey(s => s.JobId);
            modelBuilder.Entity<SubJob>().Property(s => s.Id).ValueGeneratedNever();
            modelBuilder.Entity<Note>().Property(n => n.Id).ValueGeneratedNever();
            modelBuilder.Entity<Memo>().Property(m => m.Id).ValueGeneratedNever();
            modelBuilder.Entity<Detail>().Property(d => d.Id).ValueGeneratedNever();
            modelBuilder.Entity<Tag>().Property(t => t.Id).ValueGeneratedNever();
            modelBuilder.Entity<Tag>().HasMany(t => t.Items).WithOne().HasForeignKey(i => i.TagId);
            modelBuilder.Entity<TagItem>().Property(i => i.Id).ValueGeneratedNever();
            modelBuilder.Entity<Order>().Property(o => o.Id).ValueGeneratedNever();
            modelBuilder.Entity<Order>().OwnsOne(o => o.Address).HasOne(a => a.Country).WithMany().HasForeignKey(a => a.CountryId);
        }
    }
}
