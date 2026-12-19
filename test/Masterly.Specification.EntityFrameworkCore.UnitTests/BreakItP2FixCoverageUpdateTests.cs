using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Covers how UpdateAsync attaches the owned and related entities of the entity it is given.
/// </summary>
public sealed class BreakItP2FixCoverageUpdateTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<StaffContext> _options;

    public BreakItP2FixCoverageUpdateTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<StaffContext>().UseSqlite(_connection).Options;

        using StaffContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Team
        {
            Id = 1, Name = "Blue",
            Members = [new Member { Id = 1, Name = "Ann", Address = new Address { City = "Amman" }, Phones = [new Phone { Id = 1, Number = "111" }] }]
        });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<Member> LoadDetachedAnnAsync()
    {
        await using StaffContext read = new(_options);
        return await read.Members.AsNoTracking().SingleAsync(m => m.Id == 1, Ct);
    }

    private async Task<Member> LoadSavedAnnAsync()
    {
        await using StaffContext check = new(_options);
        return await check.Members.Include(m => m.Team).SingleAsync(m => m.Id == 1, Ct);
    }

    [Fact]
    public async Task UpdateAsync_Should_Insert_An_Owned_Item_Added_Without_A_Key()
    {
        Member ann = await LoadDetachedAnnAsync();
        ann.Phones.Add(new Phone { Number = "222" });

        await using (StaffContext write = new(_options))
            await new Repository<Member>(write).UpdateAsync(ann, Ct);

        (await LoadSavedAnnAsync()).Phones.Select(p => p.Number).Order().ShouldBe(["111", "222"]);
    }

    [Fact]
    public async Task UpdateAsync_Should_Insert_An_Owned_Item_Whose_Key_Is_Not_Stored()
    {
        Member ann = await LoadDetachedAnnAsync();
        ann.Phones.Add(new Phone { Id = 50, Number = "333" });

        await using (StaffContext write = new(_options))
            await new Repository<Member>(write).UpdateAsync(ann, Ct);

        (await LoadSavedAnnAsync()).Phones.Single(p => p.Id == 50).Number.ShouldBe("333");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_The_Owned_Values_Of_An_Entity_The_Context_Already_Tracks()
    {
        await using (StaffContext context = new(_options))
        {
            Member ann = await context.Members.SingleAsync(m => m.Id == 1, Ct);
            ann.Address.City = "Irbid";

            (await new Repository<Member>(context).UpdateAsync(ann, Ct)).ShouldBe(1);
        }

        (await LoadSavedAnnAsync()).Address.City.ShouldBe("Irbid");
    }

    [Fact]
    public async Task UpdateAsync_Should_Not_Insert_A_New_Principal_The_Entity_Points_To()
    {
        Member ann = await LoadDetachedAnnAsync();
        ann.Name = "Ann B";
        ann.Team = new Team { Name = "Green" };

        await using (StaffContext write = new(_options))
            await new Repository<Member>(write).UpdateAsync(ann, Ct);

        Member saved = await LoadSavedAnnAsync();
        saved.Name.ShouldBe("Ann B");
        saved.Team.ShouldNotBeNull().Name.ShouldBe("Blue");

        await using StaffContext check = new(_options);
        (await check.Teams.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task UpdateRangeAsync_Should_Accept_Entities_Holding_Separate_Instances_Of_The_Same_Principal()
    {
        await using (StaffContext seed = new(_options))
        {
            seed.Add(new Team { Id = 2, Name = "Red" });
            seed.Add(new Member { Id = 2, Name = "Bob", TeamId = 1 });
            await seed.SaveChangesAsync(Ct);
        }

        List<Member> members;
        Team red;
        await using (StaffContext read = new(_options))
        {
            members = await read.Members.AsNoTracking().Include(m => m.Team).OrderBy(m => m.Id).ToListAsync(Ct);
            red = await read.Teams.AsNoTracking().SingleAsync(t => t.Id == 2, Ct);
        }

        members[0].Team.ShouldNotBeSameAs(members[1].Team);
        members[0].Team = red;

        await using (StaffContext write = new(_options))
        {
            await write.Teams.SingleAsync(t => t.Id == 1, Ct);
            await new Repository<Member>(write).UpdateRangeAsync(members, Ct);
        }

        members[0].Team.ShouldBeSameAs(red);

        await using StaffContext check = new(_options);
        (await check.Members.OrderBy(m => m.Id).Select(m => m.TeamId).ToListAsync(Ct)).ShouldBe([2, 1]);
        (await check.Teams.OrderBy(t => t.Id).Select(t => t.Name).ToListAsync(Ct)).ShouldBe(["Blue", "Red"]);
    }

    [Fact]
    public async Task UpdateAsync_Should_Not_Save_The_Rows_Of_A_Collection_Navigation()
    {
        Team blue;
        await using (StaffContext read = new(_options))
            blue = await read.Teams.AsNoTracking().Include(t => t.Members).SingleAsync(t => t.Id == 1, Ct);

        blue.Name = "Navy";
        blue.Members.Single().Name = "Ann B";

        await using (StaffContext write = new(_options))
            (await new Repository<Team>(write).UpdateAsync(blue, Ct)).ShouldBe(1);

        Member saved = await LoadSavedAnnAsync();
        saved.Team.ShouldNotBeNull().Name.ShouldBe("Navy");
        saved.Name.ShouldBe("Ann");
    }

    public sealed class Team
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Member> Members { get; set; } = [];
    }

    public sealed class Address
    {
        public string City { get; set; } = "";
    }

    public sealed class Phone
    {
        public int Id { get; set; }

        public string Number { get; set; } = "";
    }

    public sealed class Member
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int TeamId { get; set; }

        public Team? Team { get; set; }

        public Address Address { get; set; } = new();

        public List<Phone> Phones { get; set; } = [];
    }

    public sealed class StaffContext(DbContextOptions<StaffContext> options) : DbContext(options)
    {
        public DbSet<Member> Members => Set<Member>();

        public DbSet<Team> Teams => Set<Team>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Member>(member =>
            {
                member.Property(m => m.Id).ValueGeneratedNever();
                member.OwnsOne(m => m.Address);
                member.OwnsMany(m => m.Phones, phone =>
                {
                    phone.WithOwner().HasForeignKey("MemberId");
                    phone.HasKey(p => p.Id);
                });
            });
    }
}
