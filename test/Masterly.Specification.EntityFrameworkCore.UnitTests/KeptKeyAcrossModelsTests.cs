using Microsoft.Data.Sqlite;
using static Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP7FixCoverageDeleteTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

// Not named Order, which another test file declares in this namespace.
using OwnerOrder = BreakItP7FixCoverageDeleteTests.Order;

/// <summary>
/// An update remembers that it kept a changed foreign key over a navigation that still points to the old principal, so
/// that a second update does not write the old key back. Entity Framework Core builds the model of a context again when
/// its cache is full or the options differ, and the memory was tied to the objects of one model, so it was lost then.
/// </summary>
public sealed class KeptKeyAcrossModelsTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public KeptKeyAcrossModelsTests()
    {
        _connection.Open();
        using DeleteContext seed = NewModelContext();
        seed.Database.EnsureCreated();
        seed.AddRange(new Stage { Id = 5, Name = "Five" }, new Stage { Id = 6, Name = "Six" });
        seed.Add(new Job { Id = 1, Title = "J1", StageId = 5 });
        seed.AddRange(new Country { Id = 7, Name = "Seven" }, new Country { Id = 8, Name = "Eight" });
        seed.Add(new OwnerOrder { Id = 1, Address = new Address { Street = "Main", CountryId = 7 } });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    // Without the shared service provider, every context builds a model of its own.
    private DeleteContext NewModelContext() =>
        new(new DbContextOptionsBuilder<DeleteContext>().UseSqlite(_connection).EnableServiceProviderCaching(false).Options);

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task UpdateAsync<T>(T entity)
        where T : class
    {
        await using DeleteContext write = NewModelContext();
        await new Repository<T>(write).UpdateAsync(entity, Ct);
    }

    private async Task<Job> ReadJobAsync()
    {
        await using DeleteContext read = NewModelContext();
        return await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(Ct);
    }

    [Fact]
    public void Control_The_Contexts_Should_Not_Share_A_Model()
    {
        using DeleteContext first = NewModelContext();
        using DeleteContext second = NewModelContext();

        first.Model.ShouldNotBeSameAs(second.Model);
    }

    [Fact]
    public async Task UpdateAsync_Twice_On_Separate_Models_Should_Keep_The_Key()
    {
        Job job = await ReadJobAsync();
        job.StageId = 6;
        await UpdateAsync(job);
        job.Title = "renamed";
        await UpdateAsync(job);

        Job stored = await ReadJobAsync();
        stored.StageId.ShouldBe(6);
        stored.Title.ShouldBe("renamed");
    }

    [Fact]
    public async Task UpdateAsync_Twice_On_Separate_Models_Should_Keep_The_Key_Of_An_Owned_Entity()
    {
        OwnerOrder order;
        await using (DeleteContext read = NewModelContext())
            order = await read.Orders.AsNoTracking().Include(o => o.Address.Country).SingleAsync(Ct);

        order.Address.CountryId = 8;
        await UpdateAsync(order);
        order.Address.Street = "High";
        await UpdateAsync(order);

        await using DeleteContext check = NewModelContext();
        Address stored = (await check.Orders.AsNoTracking().SingleAsync(Ct)).Address;
        stored.CountryId.ShouldBe(8);
        stored.Street.ShouldBe("High");
    }

    // The navigation decides again once it points to another instance, whichever model saved the key before.
    [Fact]
    public async Task UpdateAsync_On_A_Separate_Model_Should_Save_A_Navigation_Moved_To_Another_Instance()
    {
        Job job = await ReadJobAsync();
        job.StageId = 6;
        await UpdateAsync(job);
        job.Stage = new Stage { Id = 5, Name = "Five" };
        await UpdateAsync(job);

        (await ReadJobAsync()).StageId.ShouldBe(5);
    }

    // A context that does not map the navigation cannot tell whether it moved, so it leaves the memory as it is.
    [Fact]
    public async Task UpdateAsync_On_A_Context_Without_The_Navigation_Should_Not_Forget_The_Kept_Key()
    {
        Job job = await ReadJobAsync();
        job.StageId = 6;
        await UpdateAsync(job);

        await using (JobContext jobs = new(new DbContextOptionsBuilder<JobContext>().UseSqlite(_connection).Options))
            await new Repository<Job>(jobs).UpdateAsync(job, Ct);

        await UpdateAsync(job);

        (await ReadJobAsync()).StageId.ShouldBe(6);
    }

    private sealed class JobContext(DbContextOptions<JobContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Job>(job =>
            {
                job.ToTable("Jobs");
                job.Ignore(j => j.Stage);
                job.Ignore(j => j.SubJobs);
            });
        }
    }
}
