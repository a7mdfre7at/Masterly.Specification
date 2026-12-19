using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 3: more attacks on the pass-2 fix of UpdateAsync. A failing test is a defect.
/// </summary>
public sealed class BreakItP3UpdateAttack2Tests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<DeskContext> _options;

    public BreakItP3UpdateAttack2Tests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<DeskContext>().UseSqlite(_connection).Options;

        using DeskContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Owner { Id = 1, Name = "Ann" });
        seed.Add(new Owner { Id = 2, Name = "Bob" });
        seed.Add(new Owner { Id = 3, Name = "Cy" });
        seed.Add(new Ticket
        {
            Id = 1, Title = "First", OwnerId = 1,
            Meta = new Meta { Source = "mail", Labels = [new Label { Text = "x" }, new Label { Text = "y" }] },
            Steps = [new Step { Text = "one" }, new Step { Text = "two" }],
            Contact = new Contact { Email = "a@b.c" },
            Tags = [new Tag { Id = 1, Text = "red" }, new Tag { Id = 2, Text = "blue" }]
        });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Factory(DbContextOptions<DeskContext> options) : IDbContextFactory<DeskContext>
    {
        public DeskContext CreateDbContext() => new(options);
    }

    private sealed class FactoryRepository<T>(IDbContextFactory<DeskContext> factory) : ContextFactoryRepositoryBase<T, DeskContext>(factory)
        where T : class;

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<Ticket> LoadSavedAsync()
    {
        await using DeskContext check = new(_options);
        return await check.Tickets.AsNoTracking().SingleAsync(t => t.Id == 1, Ct);
    }

    // The flow the factory repository documents: read, change, pass back to UpdateAsync.

    [Fact]
    public async Task Factory_UpdateAsync_Should_Save_A_Changed_Foreign_Key_Of_An_Entity_Read_With_Its_Principal()
    {
        FactoryRepository<Ticket> tickets = new(new Factory(_options));
        QuerySpecification<Ticket> byId = new QuerySpecification<Ticket>().Where(t => t.Id == 1);
        byId.Include(t => t.Owner);

        Ticket ticket = (await tickets.FirstOrDefaultAsync(byId, Ct)).ShouldNotBeNull();
        ticket.Owner.ShouldNotBeNull();

        ticket.OwnerId = 3;
        (await tickets.UpdateAsync(ticket, Ct)).ShouldBeGreaterThan(0);

        (await LoadSavedAsync()).OwnerId.ShouldBe(3);
    }

    [Fact]
    public async Task Factory_UpdateAsync_Should_Not_Duplicate_Owned_Items_With_A_Shadow_Key()
    {
        FactoryRepository<Ticket> tickets = new(new Factory(_options));
        Ticket ticket = (await tickets.GetByIdAsync(1, Ct)).ShouldNotBeNull();

        ticket.Title = "Renamed";
        await tickets.UpdateAsync(ticket, Ct);

        (await LoadSavedAsync()).Steps.Select(s => s.Text).Order().ShouldBe(["one", "two"]);
    }

    // JSON-mapped owned types.

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Json_Owned_Value_Of_A_Detached_Entity()
    {
        Ticket ticket = await LoadSavedAsync();
        ticket.Meta.ShouldNotBeNull().Source = "phone";
        ticket.Meta.Labels[0].Text = "z";

        await using (DeskContext write = new(_options))
            await new Repository<Ticket>(write).UpdateAsync(ticket, Ct);

        Ticket saved = await LoadSavedAsync();
        saved.Meta.ShouldNotBeNull().Source.ShouldBe("phone");
        saved.Meta.Labels.Select(l => l.Text).ShouldBe(["z", "y"]);
    }

    [Fact]
    public async Task UpdateAsync_Should_Leave_A_Json_Owned_Value_Alone_When_Only_The_Title_Changed()
    {
        Ticket ticket = await LoadSavedAsync();
        ticket.Title = "Renamed";

        await using (DeskContext write = new(_options))
            await new Repository<Ticket>(write).UpdateAsync(ticket, Ct);

        Ticket saved = await LoadSavedAsync();
        saved.Title.ShouldBe("Renamed");
        saved.Meta.ShouldNotBeNull().Source.ShouldBe("mail");
        saved.Meta.Labels.Select(l => l.Text).ShouldBe(["x", "y"]);
    }

    // A cleared optional owned reference.

    [Fact]
    public async Task UpdateAsync_Should_Save_An_Owned_Reference_Cleared_On_A_Detached_Entity()
    {
        Ticket ticket = await LoadSavedAsync();
        ticket.Contact = null;

        await using (DeskContext write = new(_options))
            await new Repository<Ticket>(write).UpdateAsync(ticket, Ct);

        (await LoadSavedAsync()).Contact.ShouldBeNull();
    }

    // The entity is tracked: owned collection changes.

    [Fact]
    public async Task UpdateAsync_Should_Save_Owned_Collection_Changes_Of_A_Tracked_Entity()
    {
        await using (DeskContext context = new(_options))
        {
            Ticket ticket = await context.Tickets.SingleAsync(t => t.Id == 1, Ct);
            ticket.Tags.RemoveAt(0);
            ticket.Tags.Add(new Tag { Text = "green" });
            ticket.Tags[0].Text = "navy";
            ticket.Steps.RemoveAt(0);
            ticket.Steps.Add(new Step { Text = "three" });

            await new Repository<Ticket>(context).UpdateAsync(ticket, Ct);
        }

        Ticket saved = await LoadSavedAsync();
        saved.Tags.Select(t => t.Text).Order().ShouldBe(["green", "navy"]);
        saved.Steps.Select(s => s.Text).Order().ShouldBe(["three", "two"]);
    }

    // The context already tracks the principal the detached entity points to, as another instance.

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Changed_Foreign_Key_When_The_Context_Tracks_The_Old_Principal()
    {
        Ticket ticket;
        await using (DeskContext read = new(_options))
            ticket = await read.Tickets.AsNoTracking().Include(t => t.Owner).SingleAsync(t => t.Id == 1, Ct);

        ticket.OwnerId = 2;
        ticket.Owner = null;

        await using (DeskContext write = new(_options))
        {
            await write.Owners.Include(o => o.Tickets).SingleAsync(o => o.Id == 3, Ct);
            await new Repository<Ticket>(write).UpdateAsync(ticket, Ct);
        }

        (await LoadSavedAsync()).OwnerId.ShouldBe(2);
    }

    public sealed class Owner
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Ticket> Tickets { get; set; } = [];
    }

    public sealed class Label
    {
        public string Text { get; set; } = "";
    }

    public sealed class Meta
    {
        public string Source { get; set; } = "";

        public List<Label> Labels { get; set; } = [];
    }

    public sealed class Step
    {
        public string Text { get; set; } = "";
    }

    public sealed class Contact
    {
        public string Email { get; set; } = "";
    }

    public sealed class Tag
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";
    }

    public sealed class Ticket
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int OwnerId { get; set; }

        public Owner? Owner { get; set; }

        public Meta? Meta { get; set; }

        public Contact? Contact { get; set; }

        public List<Step> Steps { get; set; } = [];

        public List<Tag> Tags { get; set; } = [];
    }

    public sealed class DeskContext(DbContextOptions<DeskContext> options) : DbContext(options)
    {
        public DbSet<Ticket> Tickets => Set<Ticket>();

        public DbSet<Owner> Owners => Set<Owner>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Owner>().Property(o => o.Id).ValueGeneratedNever();
            modelBuilder.Entity<Ticket>(ticket =>
            {
                ticket.Property(t => t.Id).ValueGeneratedNever();
                ticket.OwnsOne(t => t.Meta, meta =>
                {
                    meta.ToJson();
                    meta.OwnsMany(m => m.Labels);
                });
                ticket.OwnsOne(t => t.Contact);
                ticket.OwnsMany(t => t.Steps, step =>
                {
                    step.WithOwner().HasForeignKey("TicketId");
                    step.Property<int>("Id");
                    step.HasKey("Id");
                });
                ticket.OwnsMany(t => t.Tags, tag =>
                {
                    tag.WithOwner().HasForeignKey("TicketId");
                    tag.HasKey(t => t.Id);
                });
            });
        }
    }
}
