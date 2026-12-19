using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class BreakItP3FixCoverageOwnedReferenceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<NoteContext> _options;

    public BreakItP3FixCoverageOwnedReferenceTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<NoteContext>().UseSqlite(_connection).Options;

        using NoteContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Note { Id = 1, Title = "Bare" });
        seed.Add(new Note
        {
            Id = 2, Title = "Full",
            Address = new Address { City = "Amman", Geo = new Geo { Zone = "north" } },
            Meta = new Meta { Source = "mail" }
        });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<Note> LoadAsync(int id)
    {
        await using NoteContext check = new(_options);
        return await check.Notes.AsNoTracking().SingleAsync(n => n.Id == id, Ct);
    }

    private async Task UpdateAsync(Note note)
    {
        await using NoteContext write = new(_options);
        await new Repository<Note>(write).UpdateAsync(note, Ct);
    }

    [Fact]
    public async Task UpdateAsync_Should_Leave_An_Owned_Reference_Missing_When_None_Is_Stored()
    {
        Note note = await LoadAsync(1);
        note.Title = "Renamed";

        await UpdateAsync(note);

        Note saved = await LoadAsync(1);
        saved.Title.ShouldBe("Renamed");
        saved.Address.ShouldBeNull();
        saved.Meta.ShouldBeNull();
        note.Address.ShouldBeNull();
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Nested_Owned_Reference_Cleared_On_A_Detached_Entity()
    {
        Note note = await LoadAsync(2);
        note.Address.ShouldNotBeNull().Geo = null;

        await UpdateAsync(note);

        Note saved = await LoadAsync(2);
        saved.Address.ShouldNotBeNull().City.ShouldBe("Amman");
        saved.Address.Geo.ShouldBeNull();
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Json_Owned_Reference_Cleared_On_A_Detached_Entity()
    {
        Note note = await LoadAsync(2);
        note.Meta = null;

        await UpdateAsync(note);

        (await LoadAsync(2)).Meta.ShouldBeNull();
        note.Meta.ShouldBeNull();
    }

    public sealed class Geo
    {
        public string Zone { get; set; } = "";
    }

    public sealed class Address
    {
        public string City { get; set; } = "";

        public Geo? Geo { get; set; }
    }

    public sealed class Meta
    {
        public string Source { get; set; } = "";
    }

    public sealed class Note
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public Address? Address { get; set; }

        public Meta? Meta { get; set; }
    }

    public sealed class NoteContext(DbContextOptions<NoteContext> options) : DbContext(options)
    {
        public DbSet<Note> Notes => Set<Note>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Note>(note =>
            {
                note.Property(n => n.Id).ValueGeneratedNever();
                note.OwnsOne(n => n.Address, address => address.OwnsOne(a => a.Geo));
                note.OwnsOne(n => n.Meta, meta => meta.ToJson());
            });
    }
}
