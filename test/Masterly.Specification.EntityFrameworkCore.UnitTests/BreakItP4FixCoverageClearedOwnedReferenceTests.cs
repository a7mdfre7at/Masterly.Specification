using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class BreakItP4FixCoverageClearedOwnedReferenceTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<BoxContext> _options;

    public BreakItP4FixCoverageClearedOwnedReferenceTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<BoxContext>().UseSqlite(_connection).Options;

        using BoxContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Shelf { Id = 1, Box = new Box { Label = "tools", Items = [new Item { Name = "hammer" }] } });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<long> ScalarAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct));
    }

    [Fact]
    public async Task UpdateAsync_Should_Clear_An_Owned_Reference_Without_A_Nested_Reference_And_Leave_Shadow_Keyed_Items()
    {
        Shelf shelf;
        await using (BoxContext read = new(_options))
            shelf = await read.Shelves.AsNoTracking().SingleAsync(Ct);
        shelf.Box.ShouldNotBeNull().Lid.ShouldBeNull();
        shelf.Box = null;

        await using (BoxContext write = new(_options))
            await new Repository<Shelf>(write).UpdateAsync(shelf, Ct);

        (await ScalarAsync("select count(*) from Shelves where Box_Label is not null")).ShouldBe(0);
        (await ScalarAsync("select count(*) from Items")).ShouldBe(1);
    }

    public sealed class Lid
    {
        public string Color { get; set; } = "";
    }

    public sealed class Item
    {
        public string Name { get; set; } = "";
    }

    public sealed class Box
    {
        public string Label { get; set; } = "";

        public Lid? Lid { get; set; }

        public List<Item> Items { get; set; } = [];
    }

    public sealed class Shelf
    {
        public int Id { get; set; }

        public Box? Box { get; set; }
    }

    public sealed class BoxContext(DbContextOptions<BoxContext> options) : DbContext(options)
    {
        public DbSet<Shelf> Shelves => Set<Shelf>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Shelf>(shelf =>
            {
                shelf.Property(s => s.Id).ValueGeneratedNever();
                shelf.OwnsOne(s => s.Box, box =>
                {
                    box.OwnsOne(b => b.Lid, lid => lid.ToTable("Lids"));
                    box.OwnsMany(b => b.Items, item =>
                    {
                        item.ToTable("Items");
                        item.Property<int>("Id");
                        item.HasKey("Id");
                    });
                });
            });
    }
}
