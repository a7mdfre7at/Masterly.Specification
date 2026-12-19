using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 3: attacks on the pass-2 fix of UpdateAsync. A failing test is a defect.
/// </summary>
public sealed class BreakItP3UpdateAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<SalesContext> _options;

    public BreakItP3UpdateAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<SalesContext>().UseSqlite(_connection).Options;

        using SalesContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Country { Id = 7, Name = "Jordan" });
        seed.Add(new Customer { Id = 1, Name = "Ann" });
        seed.Add(new Customer { Id = 2, Name = "Bob" });
        seed.Add(new Customer { Id = 3, Name = "Cy" });
        seed.Add(new Order
        {
            Id = 1, Title = "First", CustomerId = 1,
            Address = new Address { City = "Amman", Geo = new Geo { Lat = 31, Lon = 35 }, Country = seed.Set<Country>().Local.Single() },
            Lines = [new Line { Sku = "A", Quantity = 1 }, new Line { Sku = "B", Quantity = 2 }],
            Depot = new Depot { Code = "D1" }
        });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<Order> LoadDetachedAsync(bool withCustomer = false)
    {
        await using SalesContext read = new(_options);
        IQueryable<Order> orders = read.Orders.AsNoTracking();
        if (withCustomer)
            orders = orders.Include(o => o.Customer);

        return await orders.SingleAsync(o => o.Id == 1, Ct);
    }

    private async Task<Order> LoadSavedAsync()
    {
        await using SalesContext check = new(_options);
        return await check.Orders.AsNoTracking().SingleAsync(o => o.Id == 1, Ct);
    }

    // 1. The caller changes the foreign key property; the navigation loaded with the entity is stale.

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Foreign_Key_Property_Changed_On_A_Detached_Entity_Loaded_With_Its_Principal()
    {
        Order order = await LoadDetachedAsync(withCustomer: true);
        order.Customer.ShouldNotBeNull().Id.ShouldBe(1);

        order.CustomerId = 3;

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await LoadSavedAsync()).CustomerId.ShouldBe(3);
    }

    [Fact]
    public async Task Control_Entry_State_Modified_Saves_A_Foreign_Key_Property_Changed_On_A_Detached_Entity_Loaded_With_Its_Principal()
    {
        Order order = await LoadDetachedAsync(withCustomer: true);
        order.CustomerId = 3;

        // What UpdateAsync was before the pass-2 fix.
        await using (SalesContext write = new(_options))
        {
            write.Entry(order).State = EntityState.Modified;
            await write.SaveChangesAsync(Ct);
        }

        (await LoadSavedAsync()).CustomerId.ShouldBe(3);
    }

    // 2. An owned collection with the conventional shadow key.

    [Fact]
    public async Task UpdateAsync_Should_Not_Duplicate_The_Items_Of_An_Owned_Collection_With_A_Shadow_Key()
    {
        Order order = await LoadDetachedAsync();
        order.Lines.Count.ShouldBe(2);
        order.Title = "Renamed";

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        Order saved = await LoadSavedAsync();
        saved.Title.ShouldBe("Renamed");
        saved.Lines.Select(l => l.Sku).Order().ShouldBe(["A", "B"]);
    }

    [Fact]
    public async Task Control_Entry_State_Modified_Does_Not_Duplicate_The_Items_Of_An_Owned_Collection_With_A_Shadow_Key()
    {
        Order order = await LoadDetachedAsync();
        order.Title = "Renamed";

        await using (SalesContext write = new(_options))
        {
            write.Entry(order).State = EntityState.Modified;
            await write.SaveChangesAsync(Ct);
        }

        Order saved = await LoadSavedAsync();
        saved.Title.ShouldBe("Renamed");
        saved.Lines.Select(l => l.Sku).Order().ShouldBe(["A", "B"]);
    }

    [Fact]
    public async Task UpdateAsync_Twice_Should_Not_Keep_Adding_Owned_Items_With_A_Shadow_Key()
    {
        for (int i = 0; i < 2; i++)
        {
            Order order = await LoadDetachedAsync();
            order.Title = $"Renamed {i}";

            await using SalesContext write = new(_options);
            await new Repository<Order>(write).UpdateAsync(order, Ct);
        }

        (await LoadSavedAsync()).Lines.Count.ShouldBe(2);
    }

    // 3. The entity is tracked and its owned reference was replaced with a new instance (an immutable value object).

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Owned_Reference_Replaced_On_A_Tracked_Entity()
    {
        await using (SalesContext context = new(_options))
        {
            Order order = await context.Orders.SingleAsync(o => o.Id == 1, Ct);
            order.Depot = new Depot { Code = "D2" };

            await new Repository<Order>(context).UpdateAsync(order, Ct);
        }

        (await LoadSavedAsync()).Depot.ShouldNotBeNull().Code.ShouldBe("D2");
    }

    [Fact]
    public async Task Control_Entry_State_Modified_Saves_An_Owned_Reference_Replaced_On_A_Tracked_Entity()
    {
        await using (SalesContext context = new(_options))
        {
            Order order = await context.Orders.SingleAsync(o => o.Id == 1, Ct);
            order.Depot = new Depot { Code = "D2" };

            context.Entry(order).State = EntityState.Modified;
            await context.SaveChangesAsync(Ct);
        }

        (await LoadSavedAsync()).Depot.ShouldNotBeNull().Code.ShouldBe("D2");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Owned_Reference_Replaced_On_A_Detached_Entity()
    {
        Order order = await LoadDetachedAsync();
        order.Depot = new Depot { Code = "D2" };

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await LoadSavedAsync()).Depot.ShouldNotBeNull().Code.ShouldBe("D2");
    }

    // 4. Nested owned types.

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Nested_Owned_Value_Of_A_Detached_Entity()
    {
        Order order = await LoadDetachedAsync();
        order.Address.ShouldNotBeNull().Geo.ShouldNotBeNull().Lat = 32;

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await LoadSavedAsync()).Address.ShouldNotBeNull().Geo.ShouldNotBeNull().Lat.ShouldBe(32);
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Nested_Owned_Value_Replaced_On_A_Detached_Entity()
    {
        Order order = await LoadDetachedAsync();
        order.Address = new Address { City = "Irbid", Geo = new Geo { Lat = 32, Lon = 36 } };

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        Order saved = await LoadSavedAsync();
        saved.Address.ShouldNotBeNull().City.ShouldBe("Irbid");
        saved.Address.Geo.ShouldNotBeNull().Lat.ShouldBe(32);
    }

    // 5. An owned entity holding a shadow foreign key that the detached copy does not carry.

    [Fact]
    public async Task UpdateAsync_Should_Not_Wipe_A_Shadow_Foreign_Key_Of_An_Owned_Entity()
    {
        Order order = await LoadDetachedAsync();
        order.Address.ShouldNotBeNull().Country.ShouldBeNull();
        order.Address.City = "Irbid";

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        await using SalesContext check = new(_options);
        (await check.Orders.Select(o => o.Address!.City).SingleAsync(Ct)).ShouldBe("Irbid");
        (await check.Orders.Select(o => EF.Property<int?>(o.Address!, "CountryId")).SingleAsync(Ct)).ShouldBe(7, await DumpAsync());
    }

    [Fact]
    public async Task UpdateAsync_Should_Not_Wipe_A_Shadow_Foreign_Key_Of_An_Owned_Entity_When_Nothing_Changed()
    {
        Order order = await LoadDetachedAsync();
        order.Title = "Renamed";

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        await using SalesContext check = new(_options);
        (await check.Orders.Select(o => EF.Property<int?>(o.Address!, "CountryId")).SingleAsync(Ct)).ShouldBe(7, await DumpAsync());
    }

    [Fact]
    public async Task Control_Entry_State_Modified_Does_Not_Wipe_A_Shadow_Foreign_Key_Of_An_Owned_Entity()
    {
        Order order = await LoadDetachedAsync();
        order.Title = "Renamed";

        await using (SalesContext write = new(_options))
        {
            write.Entry(order).State = EntityState.Modified;
            await write.SaveChangesAsync(Ct);
        }

        await using SalesContext check = new(_options);
        (await check.Orders.Select(o => EF.Property<int?>(o.Address!, "CountryId")).SingleAsync(Ct)).ShouldBe(7, await DumpAsync());
    }

    // 6. An optional owned reference cleared, or set where the database has none.

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Owned_Reference_Set_Where_The_Database_Has_None()
    {
        await using (SalesContext seed = new(_options))
        {
            seed.Add(new Order { Id = 2, Title = "Second", CustomerId = 1 });
            await seed.SaveChangesAsync(Ct);
        }

        Order order;
        await using (SalesContext read = new(_options))
            order = await read.Orders.AsNoTracking().SingleAsync(o => o.Id == 2, Ct);

        order.Depot.ShouldBeNull();
        order.Depot = new Depot { Code = "D9" };

        await using (SalesContext write = new(_options))
            await new Repository<Order>(write).UpdateAsync(order, Ct);

        await using SalesContext check = new(_options);
        (await check.Orders.AsNoTracking().SingleAsync(o => o.Id == 2, Ct)).Depot.ShouldNotBeNull().Code.ShouldBe("D9");
    }

    private async Task<string> DumpAsync()
    {
        await using SalesContext check = new(_options);
        await using System.Data.Common.DbCommand command = check.Database.GetDbConnection().CreateCommand();
        command.CommandText = "select * from Orders";
        await using System.Data.Common.DbDataReader reader = await command.ExecuteReaderAsync(Ct);
        System.Text.StringBuilder text = new();
        while (await reader.ReadAsync(Ct))
        {
            for (int i = 0; i < reader.FieldCount; i++)
                text.Append(reader.GetName(i)).Append('=').Append(reader.IsDBNull(i) ? "NULL" : reader.GetValue(i)).Append("; ");
            text.AppendLine();
        }

        return text.ToString();
    }

    public sealed class Customer
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Country
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Geo
    {
        public int Lat { get; set; }

        public int Lon { get; set; }
    }

    public sealed class Address
    {
        public string City { get; set; } = "";

        public Geo? Geo { get; set; }

        public Country? Country { get; set; }
    }

    public sealed class Depot
    {
        public string Code { get; set; } = "";
    }

    public sealed class Line
    {
        public string Sku { get; set; } = "";

        public int Quantity { get; set; }
    }

    public sealed class Order
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int CustomerId { get; set; }

        public Customer? Customer { get; set; }

        public Address? Address { get; set; }

        public Depot? Depot { get; set; }

        public List<Line> Lines { get; set; } = [];
    }

    public sealed class SalesContext(DbContextOptions<SalesContext> options) : DbContext(options)
    {
        public DbSet<Order> Orders => Set<Order>();

        public DbSet<Customer> Customers => Set<Customer>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Customer>().Property(c => c.Id).ValueGeneratedNever();
            modelBuilder.Entity<Country>().Property(c => c.Id).ValueGeneratedNever();
            modelBuilder.Entity<Order>(order =>
            {
                order.Property(o => o.Id).ValueGeneratedNever();
                order.OwnsOne(o => o.Address, address =>
                {
                    address.OwnsOne(a => a.Geo);
                    address.HasOne(a => a.Country).WithMany();
                });
                order.OwnsOne(o => o.Depot);

                // A value object has no key of its own: the key is a shadow property, as in the
                // owned-collection example of the EF Core documentation.
                order.OwnsMany(o => o.Lines, line =>
                {
                    line.WithOwner().HasForeignKey("OrderId");
                    line.Property<int>("Id");
                    line.HasKey("Id");
                });
            });
        }
    }
}
