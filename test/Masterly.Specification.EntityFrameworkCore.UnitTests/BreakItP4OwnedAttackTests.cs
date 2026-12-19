using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Sales = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP3UpdateAttackTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 4: attacks on the pass-3 fixes of UpdateAsync for owned entities. A failing test is a defect.
/// </summary>
public sealed class BreakItP4OwnedAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<Sales.SalesContext> _sales;
    private readonly DbContextOptions<StoreContext> _stores;

    public BreakItP4OwnedAttackTests()
    {
        _connection.Open();
        _sales = new DbContextOptionsBuilder<Sales.SalesContext>().UseSqlite(_connection).Options;
        _stores = new DbContextOptionsBuilder<StoreContext>().UseSqlite(_connection).Options;

        using (Sales.SalesContext seed = new(_sales))
        {
            seed.Database.EnsureCreated();
            Sales.Country jordan = new() { Id = 7, Name = "Jordan" };
            seed.Add(jordan);
            seed.Add(new Sales.Country { Id = 8, Name = "Egypt" });
            seed.Add(new Sales.Customer { Id = 1, Name = "Ann" });
            seed.Add(new Sales.Order
            {
                Id = 1, Title = "First", CustomerId = 1,
                Address = new Sales.Address { City = "Amman", Country = jordan },
                Depot = new Sales.Depot { Code = "D1" }
            });
            seed.Add(new Sales.Order
            {
                Id = 2, Title = "Second", CustomerId = 1,
                Address = new Sales.Address { City = "Zarqa" }
            });
            seed.SaveChanges();
        }

        using StoreContext stores = new(_stores);
        ((IRelationalDatabaseCreator)stores.GetService<IDatabaseCreator>()).CreateTables();
        stores.Add(new Store
        {
            Id = 1, Name = "Main", Version = 1,
            Address = new Address
            {
                City = "Amman",
                Geo = new Geo { Zone = "north" },
                Extra = new Extra { Note = "ring twice" },
                Phones = [new Phone { Id = 1, Number = "111" }, new Phone { Id = 2, Number = "222" }]
            },
            Tags = [new Tag { Id = 1, Text = "red", Notes = [new TagNote { Text = "n1" }] }]
        });
        stores.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<Sales.Order> LoadOrderAsync(int id)
    {
        await using Sales.SalesContext read = new(_sales);
        return await read.Orders.AsNoTracking().Include(o => o.Address!.Country).SingleAsync(o => o.Id == id, Ct);
    }

    private async Task<int?> CountryIdAsync(int id)
    {
        await using Sales.SalesContext check = new(_sales);
        return await check.Orders.Where(o => o.Id == id).Select(o => EF.Property<int?>(o.Address!, "CountryId")).SingleAsync(Ct);
    }

    private async Task<Store> LoadStoreAsync()
    {
        await using StoreContext read = new(_stores);
        return await read.Stores.AsNoTracking().SingleAsync(Ct);
    }

    private async Task UpdateStoreAsync(Store store)
    {
        await using StoreContext write = new(_stores);
        await new Repository<Store>(write).UpdateAsync(store, Ct);
    }

    private async Task<long> ScalarAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(await command.ExecuteScalarAsync(Ct));
    }

    // 1. An owned entity points to a regular entity through a shadow foreign key; the navigation is the only
    //    way to change it.

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Reference_Of_An_Owned_Entity_Moved_To_Another_Row()
    {
        Sales.Order order = await LoadOrderAsync(1);
        order.Address.ShouldNotBeNull().Country = new Sales.Country { Id = 8, Name = "Egypt" };

        await using (Sales.SalesContext write = new(_sales))
            await new Repository<Sales.Order>(write).UpdateAsync(order, Ct);

        (await CountryIdAsync(1)).ShouldBe(8);
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Reference_Of_An_Owned_Entity_Set_Where_None_Was_Stored()
    {
        Sales.Order order = await LoadOrderAsync(2);
        order.Address.ShouldNotBeNull().Country.ShouldBeNull();
        order.Address.Country = new Sales.Country { Id = 8, Name = "Egypt" };

        await using (Sales.SalesContext write = new(_sales))
            await new Repository<Sales.Order>(write).UpdateAsync(order, Ct);

        (await CountryIdAsync(2)).ShouldBe(8);
    }

    // 2. A tracked entity whose owned reference the caller cleared: EF already deletes it.

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Owned_Reference_Cleared_On_A_Tracked_Entity()
    {
        await using (Sales.SalesContext write = new(_sales))
        {
            Sales.Order order = await write.Orders.SingleAsync(o => o.Id == 1, Ct);
            order.Depot.ShouldNotBeNull();
            order.Depot = null;
            order.Address = null;
            await new Repository<Sales.Order>(write).UpdateAsync(order, Ct);
            order.Depot.ShouldBeNull();
        }

        await using Sales.SalesContext check = new(_sales);
        Sales.Order saved = await check.Orders.AsNoTracking().SingleAsync(o => o.Id == 1, Ct);
        saved.Depot.ShouldBeNull();
        saved.Address.ShouldBeNull();
    }

    [Fact]
    public async Task UpdateAsync_Should_Accept_A_Tracked_Entity_Without_An_Owned_Reference()
    {
        await using (Sales.SalesContext write = new(_sales))
        {
            Sales.Order order = await write.Orders.SingleAsync(o => o.Id == 2, Ct);
            order.Depot.ShouldBeNull();
            order.Title = "Renamed";
            await new Repository<Sales.Order>(write).UpdateAsync(order, Ct);
        }

        await using Sales.SalesContext check = new(_sales);
        Sales.Order saved = await check.Orders.AsNoTracking().SingleAsync(o => o.Id == 2, Ct);
        saved.Title.ShouldBe("Renamed");
        saved.Depot.ShouldBeNull();
        saved.Address.ShouldNotBeNull().City.ShouldBe("Zarqa");
    }

    // 3. The cleared owned reference owns more: a nested reference in the same table, one in its own table
    //    and a collection.

    [Fact]
    public async Task UpdateAsync_Should_Delete_Everything_A_Cleared_Owned_Reference_Owned()
    {
        Store store = await LoadStoreAsync();
        store.Address = null;

        await UpdateStoreAsync(store);

        (await LoadStoreAsync()).Address.ShouldBeNull();
        long phones = await ScalarAsync("select count(*) from Phones");
        long extras = await ScalarAsync("select count(*) from Extras");
        long zones = await ScalarAsync("select count(*) from Stores where Address_Geo_Zone is not null");
        $"phones={phones} extras={extras} zones={zones}".ShouldBe("phones=0 extras=0 zones=0");
    }

    [Fact]
    public async Task UpdateAsync_Should_Not_Bring_Back_What_A_Cleared_Owned_Reference_Owned()
    {
        Store store = await LoadStoreAsync();
        store.Address = null;
        await UpdateStoreAsync(store);

        store = await LoadStoreAsync();
        store.Address.ShouldBeNull();
        store.Address = new Address { City = "Irbid" };
        await UpdateStoreAsync(store);

        Store saved = await LoadStoreAsync();
        saved.Address.ShouldNotBeNull().City.ShouldBe("Irbid");
        $"geo={saved.Address.Geo?.Zone} extra={saved.Address.Extra?.Note} phones={saved.Address.Phones.Count}".ShouldBe("geo= extra= phones=0");
    }

    // Control: what the context does for a tracked entity.
    [Fact]
    public async Task Control_A_Tracked_Entity_Deletes_Everything_A_Cleared_Owned_Reference_Owned()
    {
        await using (StoreContext write = new(_stores))
        {
            Store store = await write.Stores.SingleAsync(Ct);
            store.Address = null;
            await write.SaveChangesAsync(Ct);
        }

        (await LoadStoreAsync()).Address.ShouldBeNull();
        (await ScalarAsync("select count(*) from Phones")).ShouldBe(0);
        (await ScalarAsync("select count(*) from Extras")).ShouldBe(0);
        (await ScalarAsync("select count(*) from Stores where Address_Geo_Zone is not null")).ShouldBe(0);
    }

    // 4. A new owned parent whose collection has a shadow key: there is nothing stored to leave as stored.

    [Fact]
    public async Task Control_Update_Inserts_The_Shadow_Keyed_Items_Of_A_New_Owned_Item_On_A_Tracked_Entity()
    {
        await using (StoreContext write = new(_stores))
        {
            Store store = await write.Stores.SingleAsync(Ct);
            store.Tags.Add(new Tag { Id = 5, Text = "new", Notes = [new TagNote { Text = "a" }, new TagNote { Text = "b" }] });
            await new Repository<Store>(write).UpdateAsync(store, Ct);
        }

        Store saved = await LoadStoreAsync();
        saved.Tags.Single(t => t.Id == 5).Notes.Select(n => n.Text).Order().ShouldBe(["a", "b"]);
    }

    // 5. The owner has a concurrency token and an owned entity in the same table.

    [Fact]
    public async Task UpdateAsync_Should_Report_A_Concurrency_Conflict_For_An_Owner_With_A_Table_Split_Owned_Entity()
    {
        Store store = await LoadStoreAsync();
        store.Address.ShouldNotBeNull().City = "Mine";

        await using (StoreContext other = new(_stores))
        {
            Store theirs = await other.Stores.SingleAsync(Ct);
            theirs.Name = "Theirs";
            theirs.Version = 2;
            await other.SaveChangesAsync(Ct);
        }

        await using StoreContext write = new(_stores);
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => new Repository<Store>(write).UpdateAsync(store, Ct));

        (await LoadStoreAsync()).Name.ShouldBe("Theirs");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Owner_With_A_Concurrency_Token_And_A_Table_Split_Owned_Entity()
    {
        Store store = await LoadStoreAsync();
        store.Address.ShouldNotBeNull().City = "Mine";

        await UpdateStoreAsync(store);

        Store saved = await LoadStoreAsync();
        saved.Version.ShouldBe(1);
        saved.Address.ShouldNotBeNull().City.ShouldBe("Mine");
        saved.Address.Geo.ShouldNotBeNull().Zone.ShouldBe("north");
        saved.Address.Phones.Count.ShouldBe(2);
        saved.Tags.Single().Notes.Count.ShouldBe(1);
    }

    public sealed class Geo
    {
        public string Zone { get; set; } = "";
    }

    public sealed class Extra
    {
        public string Note { get; set; } = "";
    }

    public sealed class Phone
    {
        public int Id { get; set; }

        public string Number { get; set; } = "";
    }

    public sealed class Address
    {
        public string City { get; set; } = "";

        public Geo? Geo { get; set; }

        public Extra? Extra { get; set; }

        public List<Phone> Phones { get; set; } = [];
    }

    public sealed class TagNote
    {
        public string Text { get; set; } = "";
    }

    public sealed class Tag
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public List<TagNote> Notes { get; set; } = [];
    }

    public sealed class Store
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int Version { get; set; }

        public Address? Address { get; set; }

        public List<Tag> Tags { get; set; } = [];
    }

    public sealed class StoreContext(DbContextOptions<StoreContext> options) : DbContext(options)
    {
        public DbSet<Store> Stores => Set<Store>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Store>(store =>
            {
                store.Property(s => s.Id).ValueGeneratedNever();
                store.Property(s => s.Version).IsConcurrencyToken();
                store.OwnsOne(s => s.Address, address =>
                {
                    address.OwnsOne(a => a.Geo);
                    address.OwnsOne(a => a.Extra, extra => extra.ToTable("Extras"));
                    address.OwnsMany(a => a.Phones, phone =>
                    {
                        phone.ToTable("Phones");
                        phone.WithOwner().HasForeignKey("StoreId");
                        phone.HasKey(p => p.Id);
                        phone.Property(p => p.Id).ValueGeneratedNever();
                    });
                });
                store.OwnsMany(s => s.Tags, tag =>
                {
                    tag.ToTable("StoreTags");
                    tag.WithOwner().HasForeignKey("StoreId");
                    tag.HasKey(t => t.Id);
                    tag.Property(t => t.Id).ValueGeneratedNever();
                    tag.OwnsMany(t => t.Notes, note =>
                    {
                        note.ToTable("StoreTagNotes");
                        note.WithOwner().HasForeignKey("TagId");
                        note.Property<int>("Id");
                        note.HasKey("Id");
                    });
                });
            });
    }
}
