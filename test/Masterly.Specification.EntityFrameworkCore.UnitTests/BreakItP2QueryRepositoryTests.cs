using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2, area query-repository-fixes. Every test states the claimed behaviour;
/// a failing test is a defect.
/// </summary>
public sealed class BreakItP2QueryRepositoryTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public BreakItP2QueryRepositoryTests()
    {
        _db = _database.CreateContext();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    // ---- A: first keyset page of a descending string key -----------------------------------

    [Fact]
    public async Task First_Keyset_Page_Of_A_Descending_Required_String_Key_Should_Hold_The_First_Rows_Sql()
    {
        // Customer.Name is a required column: no row has a null key.
        QuerySpecification<Customer> first = Spec.Query<Customer>()
            .OrderByDescending(c => c.Name)
            .Page(new KeysetPage(After: null, Size: 2));

        List<string> names = (await _db.Customers.ToListAsync(first, Ct)).Select(c => c.Name).ToList();

        names.ShouldBe(["Eve", "Carol"]);
    }

    [Fact]
    public async Task First_Keyset_Page_Of_A_Descending_Required_String_Key_Should_Hold_The_First_Rows_In_Memory()
    {
        QuerySpecification<Customer> first = Spec.Query<Customer>()
            .OrderByDescending(c => c.Name)
            .Page(new KeysetPage(After: null, Size: 2));

        List<Customer> all = await _db.Customers.ToListAsync(Ct);
        PagedResult<Customer> page = first.ToPagedResult(all);

        page.Items.Count.ShouldBe(2);
        page.HasNextPage.ShouldBeTrue();
    }

    [Fact]
    public async Task Paging_By_PageRequest_Should_Reach_Every_Row_Of_A_Descending_String_Key()
    {
        // The README's GetOrders(PageRequest) shape: the caller only ever sends page requests.
        List<string> seen = [];
        object? after = null;

        for (int guard = 0; guard < 10; guard++)
        {
            QuerySpecification<Customer> query = Spec.Query<Customer>()
                .OrderByDescending(c => c.Name)
                .Page(new KeysetPage(after, 2));

            PagedResult<Customer> page = await _db.Customers.ToPagedResultAsync(query, Ct);
            seen.AddRange(page.Items.Select(c => c.Name));

            if (!page.HasNextPage || page.Items.Count == 0)
                break;

            after = page.Items[^1].Name;
        }

        seen.ShouldBe(["Eve", "Carol", "Bob", "Alice", "100% Dave"]);
    }

    // ---- D: keyset page and a post-processor that drops an item ----------------------------

    [Fact]
    public async Task A_Full_Keyset_Page_Should_Still_Claim_A_Next_Page_When_Post_Processing_Drops_An_Item()
    {
        // Five customers, ids 1..5. Page of 2 after id 1 reads ids 2 and 3; ids 4 and 5 follow.
        QuerySpecification<Customer> query = Spec.Query<Customer>()
            .OrderBy(c => c.Id)
            .Page(new KeysetPage(After: 1, Size: 2))
            .PostProcess(customers => customers.Where(c => c.Name != "Bob"));

        PagedResult<Customer> page = await _db.Customers.ToPagedResultAsync(query, Ct);

        page.Items.Select(c => c.Id).ShouldBe([3]);
        page.HasNextPage.ShouldBeTrue("ids 4 and 5 have not been returned yet");
    }

    // ---- E: PostProcess on a specification that is then projected ---------------------------

    // ---- F: GetByIdAsync ---------------------------------------------------------------------

    [Fact]
    public async Task GetByIdAsync_Should_Accept_A_Key_Held_As_Object()
    {
        // FindAsync([id]) accepted a boxed key; a route value or a generic handler holds it that way.
        object id = 2;

        Customer? customer = await new Repository<Customer>(_db).GetByIdAsync(id, Ct);

        customer.ShouldNotBeNull().Name.ShouldBe("Bob");
    }

    [Fact]
    public async Task GetByIdAsync_Should_Find_An_Entity_Keyed_By_A_Struct_Without_Operators()
    {
        using SqliteConnection connection = new("DataSource=:memory:");
        connection.Open();
        DbContextOptions<TicketContext> options = new DbContextOptionsBuilder<TicketContext>().UseSqlite(connection).Options;

        await using (TicketContext seed = new(options))
        {
            await seed.Database.EnsureCreatedAsync(Ct);
            seed.Add(new Ticket { Id = new TicketId(7), Title = "seven" });
            await seed.SaveChangesAsync(Ct);
        }

        await using TicketContext context = new(options);

        // What the method did before the fix.
        (await context.Set<Ticket>().FindAsync([new TicketId(7)], Ct)).ShouldNotBeNull();
        context.ChangeTracker.Clear();

        Ticket? ticket = await new Repository<Ticket>(context).GetByIdAsync(new TicketId(7), Ct);
        ticket.ShouldNotBeNull().Title.ShouldBe("seven");
    }

    public readonly struct TicketId(int value) : IEquatable<TicketId>
    {
        public int Value { get; } = value;

        public bool Equals(TicketId other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is TicketId other && Equals(other);

        public override int GetHashCode() => Value;
    }

    public sealed class Ticket
    {
        public TicketId Id { get; set; }

        public string Title { get; set; } = "";
    }

    public sealed class TicketContext(DbContextOptions<TicketContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Ticket>(ticket =>
            {
                ticket.HasKey(t => t.Id);
                ticket.Property(t => t.Id).HasConversion(id => id.Value, value => new TicketId(value)).ValueGeneratedNever();
            });
    }
}
