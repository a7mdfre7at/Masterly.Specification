using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2: what UpdateAsync writes for a detached entity. A failing test is a defect.
/// </summary>
public sealed class BreakItP2UpdateTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<OfficeContext> _options;

    public BreakItP2UpdateTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<OfficeContext>().UseSqlite(_connection).Options;

        using OfficeContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Team { Id = 1, Name = "Blue" });
        seed.Add(new Team { Id = 2, Name = "Red" });
        seed.Add(new Employee
        {
            Id = 1, Name = "Ann", TeamId = 1,
            Address = new Address { City = "Amman", Street = "Rainbow St" },
            Phones = [new Phone { Number = "111" }]
        });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Factory(DbContextOptions<OfficeContext> options) : IDbContextFactory<OfficeContext>
    {
        public OfficeContext CreateDbContext() => new(options);
    }

    private sealed class FactoryRepository<T>(IDbContextFactory<OfficeContext> factory) : ContextFactoryRepositoryBase<T, OfficeContext>(factory)
        where T : class;

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Change_To_An_Owned_Value_Of_The_Given_Entity_Through_The_Factory_Repository()
    {
        FactoryRepository<Employee> employees = new(new Factory(_options));

        // The factory repository returns entities detached and tells the caller to pass them back to UpdateAsync.
        Employee ann = (await employees.GetByIdAsync(1, Ct)).ShouldNotBeNull();
        ann.Address.City.ShouldBe("Amman");

        ann.Name = "Ann B";
        ann.Address.City = "Irbid";
        await employees.UpdateAsync(ann, Ct);

        await using OfficeContext check = new(_options);
        Employee saved = await check.Employees.SingleAsync(e => e.Id == 1, Ct);
        saved.Name.ShouldBe("Ann B");
        saved.Address.City.ShouldBe("Irbid");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Change_To_An_Owned_Value_Of_A_Detached_Entity()
    {
        Employee ann;
        await using (OfficeContext read = new(_options))
            ann = await read.Employees.AsNoTracking().SingleAsync(e => e.Id == 1, Ct);

        ann.Address.Street = "Mecca St";

        await using (OfficeContext write = new(_options))
            await new Repository<Employee>(write).UpdateAsync(ann, Ct);

        await using OfficeContext check = new(_options);
        (await check.Employees.SingleAsync(e => e.Id == 1, Ct)).Address.Street.ShouldBe("Mecca St");
    }

    [Fact]
    public async Task UpdateRangeAsync_Should_Save_A_Change_To_An_Owned_Collection_Of_A_Detached_Entity()
    {
        Employee ann;
        await using (OfficeContext read = new(_options))
            ann = await read.Employees.AsNoTracking().SingleAsync(e => e.Id == 1, Ct);

        ann.Phones.Single().Number = "999";

        await using (OfficeContext write = new(_options))
            await new Repository<Employee>(write).UpdateRangeAsync([ann], Ct);

        await using OfficeContext check = new(_options);
        (await check.Employees.SingleAsync(e => e.Id == 1, Ct)).Phones.Single().Number.ShouldBe("999");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Reference_Moved_To_Another_Row_On_A_Detached_Entity()
    {
        Employee ann;
        Team red;
        await using (OfficeContext read = new(_options))
        {
            ann = await read.Employees.AsNoTracking().Include(e => e.Team).SingleAsync(e => e.Id == 1, Ct);
            red = await read.Teams.AsNoTracking().SingleAsync(t => t.Id == 2, Ct);
        }

        // The employee's own foreign key is what changes; the team rows are not touched.
        ann.Team = red;

        await using (OfficeContext write = new(_options))
            await new Repository<Employee>(write).UpdateAsync(ann, Ct);

        await using OfficeContext check = new(_options);
        (await check.Employees.SingleAsync(e => e.Id == 1, Ct)).TeamId.ShouldBe(2);
    }

    // Controls: what the same calls did before the fix, when UpdateAsync was DbSet.Update.

    [Fact]
    public async Task Control_DbSet_Update_Saves_The_Owned_Values_Of_A_Detached_Entity()
    {
        Employee ann;
        await using (OfficeContext read = new(_options))
            ann = await read.Employees.AsNoTracking().SingleAsync(e => e.Id == 1, Ct);

        ann.Address.Street = "Mecca St";
        ann.Phones.Single().Number = "999";

        await using (OfficeContext write = new(_options))
        {
            write.Set<Employee>().Update(ann);
            await write.SaveChangesAsync(Ct);
        }

        await using OfficeContext check = new(_options);
        Employee saved = await check.Employees.SingleAsync(e => e.Id == 1, Ct);
        saved.Address.Street.ShouldBe("Mecca St");
        saved.Phones.Single().Number.ShouldBe("999");
    }

    [Fact]
    public async Task Control_DbSet_Update_Saves_A_Reference_Moved_To_Another_Row()
    {
        Employee ann;
        Team red;
        await using (OfficeContext read = new(_options))
        {
            ann = await read.Employees.AsNoTracking().Include(e => e.Team).SingleAsync(e => e.Id == 1, Ct);
            red = await read.Teams.AsNoTracking().SingleAsync(t => t.Id == 2, Ct);
        }

        ann.Team = red;

        await using (OfficeContext write = new(_options))
        {
            write.Set<Employee>().Update(ann);
            await write.SaveChangesAsync(Ct);
        }

        await using OfficeContext check = new(_options);
        (await check.Employees.SingleAsync(e => e.Id == 1, Ct)).TeamId.ShouldBe(2);
    }

    [Fact]
    public async Task UpdateAsync_Should_Report_A_Row_Saved_Only_When_The_Owned_Change_Was_Saved()
    {
        FactoryRepository<Employee> employees = new(new Factory(_options));
        Employee ann = (await employees.GetByIdAsync(1, Ct)).ShouldNotBeNull();

        // Only the owned value changes.
        ann.Address.City = "Irbid";
        int written = await employees.UpdateAsync(ann, Ct);

        await using OfficeContext check = new(_options);
        string city = (await check.Employees.SingleAsync(e => e.Id == 1, Ct)).Address.City;

        // No exception and a success count, yet the change is not in the database.
        (written, city).ShouldBe((1, "Irbid"));
    }

    public sealed class Team
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Address
    {
        public string City { get; set; } = "";

        public string Street { get; set; } = "";
    }

    public sealed class Phone
    {
        public int Id { get; set; }

        public string Number { get; set; } = "";
    }

    public sealed class Employee
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int TeamId { get; set; }

        public Team? Team { get; set; }

        public Address Address { get; set; } = new();

        public List<Phone> Phones { get; set; } = [];
    }

    public sealed class OfficeContext(DbContextOptions<OfficeContext> options) : DbContext(options)
    {
        public DbSet<Employee> Employees => Set<Employee>();

        public DbSet<Team> Teams => Set<Team>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Team>().Property(t => t.Id).ValueGeneratedNever();
            modelBuilder.Entity<Employee>(employee =>
            {
                employee.Property(e => e.Id).ValueGeneratedNever();
                employee.OwnsOne(e => e.Address);
                employee.OwnsMany(e => e.Phones, phone =>
                {
                    phone.WithOwner().HasForeignKey("EmployeeId");
                    phone.HasKey(p => p.Id);
                });
            });
        }
    }
}
