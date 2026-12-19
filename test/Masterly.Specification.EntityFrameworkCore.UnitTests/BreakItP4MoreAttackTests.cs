using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Lib = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP4ForeignKeyAttackTests;
using Owned = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP4OwnedAttackTests;
using Sales = Masterly.Specification.EntityFrameworkCore.UnitTests.BreakItP3UpdateAttackTests;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 4: further attacks on the pass-3 fixes of UpdateAsync and GetByIdAsync. A failing test is a defect.
/// </summary>
public sealed class BreakItP4MoreAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<Lib.LibContext> _options;
    private readonly DbContextOptions<Owned.StoreContext> _stores;

    public BreakItP4MoreAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<Lib.LibContext>().UseSqlite(_connection).Options;
        _stores = new DbContextOptionsBuilder<Owned.StoreContext>().UseSqlite(_connection).Options;

        using (Lib.LibContext seed = new(_options))
        {
            seed.Database.EnsureCreated();
            seed.Add(new Lib.Team { Id = 1, Name = "Red" });
            seed.Add(new Lib.Team { Id = 2, Name = "Blue" });
            seed.Add(new Lib.Team { Id = 3, Name = "Green" });
            seed.Add(new Lib.Member { Id = 1, Name = "Mo", TeamId = 1 });
            seed.SaveChanges();
        }

        using Owned.StoreContext stores = new(_stores);
        ((IRelationalDatabaseCreator)stores.GetService<IDatabaseCreator>()).CreateTables();
        stores.Add(new Owned.Store { Id = 1, Name = "Main", Version = 1, Tags = [new Owned.Tag { Id = 1, Text = "red" }] });
        stores.Add(new Owned.Store { Id = 2, Name = "Other", Version = 1, Tags = [new Owned.Tag { Id = 7, Text = "theirs" }] });
        stores.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private sealed class Factory<TContext>(Func<TContext> create) : IDbContextFactory<TContext>
        where TContext : DbContext
    {
        public TContext CreateDbContext() => create();
    }

    private sealed class FactoryRepository<T, TContext>(IDbContextFactory<TContext> factory) : ContextFactoryRepositoryBase<T, TContext>(factory)
        where T : class
        where TContext : DbContext;

    private async Task<Lib.Member> ReadMemberAsync()
    {
        await using Lib.LibContext read = new(_options);
        return await read.Members.AsNoTracking().Include(m => m.Team).SingleAsync(Ct);
    }

    private async Task<int> SavedTeamIdAsync()
    {
        await using Lib.LibContext check = new(_options);
        return (await check.Members.AsNoTracking().SingleAsync(Ct)).TeamId;
    }

    private async Task SomeoneElseMovesTheMemberToAsync(int teamId)
    {
        await using Lib.LibContext other = new(_options);
        (await other.Members.SingleAsync(Ct)).TeamId = teamId;
        await other.SaveChangesAsync(Ct);
    }

    // 1b. The entity was built by the caller with the navigation only; the foreign key property was left alone.

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task UpdateAsync_Should_Save_The_Reference_Of_An_Entity_Built_With_Its_Navigation_Only(int teamId)
    {
        Lib.Member member = new() { Id = 1, Name = "Mo", Team = new Lib.Team { Id = teamId, Name = "Any" } };

        await using (Lib.LibContext write = new(_options))
            await new Repository<Lib.Member>(write).UpdateAsync(member, Ct);

        (await SavedTeamIdAsync()).ShouldBe(teamId);
    }

    // 2. The context already tracks a principal, as another instance than the one the entity holds.

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task UpdateAsync_Should_Keep_A_Changed_Foreign_Key_When_The_Context_Tracks_A_Principal_As_Another_Instance(int tracked)
    {
        Lib.Member member = await ReadMemberAsync();
        member.TeamId = 2;

        await using (Lib.LibContext write = new(_options))
        {
            await write.Teams.SingleAsync(t => t.Id == tracked, Ct);
            await new Repository<Lib.Member>(write).UpdateAsync(member, Ct);
        }

        (await SavedTeamIdAsync()).ShouldBe(2);
    }

    // 3. An owned item whose key is the key of an item stored under another owner.

    [Fact]
    public async Task UpdateAsync_Should_Not_Overwrite_An_Owned_Item_Of_Another_Owner()
    {
        Owned.Store store;
        await using (Owned.StoreContext read = new(_stores))
            store = await read.Stores.AsNoTracking().SingleAsync(s => s.Id == 1, Ct);

        store.Tags.Add(new Owned.Tag { Id = 7, Text = "mine" });

        try
        {
            await using Owned.StoreContext write = new(_stores);
            await new Repository<Owned.Store>(write).UpdateAsync(store, Ct);
        }
        catch (DbUpdateException)
        {
            // A refused write is fine; a silent write to the other owner's row is not.
        }

        await using Owned.StoreContext check = new(_stores);
        Owned.Store other = await check.Stores.AsNoTracking().SingleAsync(s => s.Id == 2, Ct);
        other.Tags.Select(t => $"{t.Id}:{t.Text}").ShouldBe(["7:theirs"]);
    }

    // 4. The provider that is not relational.

    [Fact]
    public async Task UpdateAsync_On_The_In_Memory_Provider_Should_Save_A_Changed_Foreign_Key_And_A_Cleared_Owned_Reference()
    {
        DbContextOptions<Sales.SalesContext> options = new DbContextOptionsBuilder<Sales.SalesContext>()
            .UseInMemoryDatabase($"breakit_p4_query_p3_fixes_a-{Guid.NewGuid()}").Options;

        await using (Sales.SalesContext seed = new(options))
        {
            seed.Add(new Sales.Customer { Id = 1, Name = "Ann" });
            seed.Add(new Sales.Customer { Id = 2, Name = "Bob" });
            seed.Add(new Sales.Order
            {
                Id = 1, Title = "First", CustomerId = 1,
                Address = new Sales.Address { City = "Amman", Geo = new Sales.Geo { Lat = 1, Lon = 2 } },
                Depot = new Sales.Depot { Code = "D1" },
                Lines = [new Sales.Line { Sku = "A", Quantity = 1 }]
            });
            await seed.SaveChangesAsync(Ct);
        }

        Sales.Order order;
        await using (Sales.SalesContext read = new(options))
            order = await read.Orders.AsNoTracking().Include(o => o.Customer).SingleAsync(Ct);

        order.CustomerId = 2;
        order.Depot = null;
        order.Address.ShouldNotBeNull().City = "Irbid";

        await using (Sales.SalesContext write = new(options))
            await new Repository<Sales.Order>(write).UpdateAsync(order, Ct);

        await using Sales.SalesContext check = new(options);
        Sales.Order saved = await check.Orders.AsNoTracking().SingleAsync(Ct);
        saved.CustomerId.ShouldBe(2);
        saved.Depot.ShouldBeNull();
        saved.Address.ShouldNotBeNull().City.ShouldBe("Irbid");
        saved.Address.Geo.ShouldNotBeNull().Lat.ShouldBe(1);
        saved.Lines.Count.ShouldBe(1);
    }

    // 5. GetByIdAsync with a null key, now that the constraint is gone.

    [Fact]
    public async Task GetByIdAsync_Should_Return_Null_For_A_Null_Key()
    {
        await using Lib.LibContext context = new(_options);

        (await new Repository<Lib.Member>(context).GetByIdAsync<int?>(null, Ct)).ShouldBeNull();
        (await new Repository<Lib.Member>(context).GetByIdAsync<object?>(null, Ct)).ShouldBeNull();
        (await new Repository<Lib.Member>(context).GetByIdAsync<string?>(null, Ct)).ShouldBeNull();
        (await new Repository<Lib.Vault>(context).GetByIdAsync<byte[]?>(null, Ct)).ShouldBeNull();

        FactoryRepository<Lib.Member, Lib.LibContext> factory = new(new Factory<Lib.LibContext>(() => new Lib.LibContext(_options)));
        (await factory.GetByIdAsync<int?>(null, Ct)).ShouldBeNull();
        (await factory.GetByIdAsync<int?>(1, Ct)).ShouldNotBeNull();

        InMemoryRepository<Lib.Member> memory = new([new Lib.Member { Id = 1, Name = "Mo" }]);
        (await memory.GetByIdAsync<int?>(null, Ct)).ShouldBeNull();
        (await memory.GetByIdAsync<object?>(null, Ct)).ShouldBeNull();
        (await memory.GetByIdAsync<int?>(1, Ct)).ShouldNotBeNull();
    }
}
