using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Coverage for the BI-4.6 fix: a tracked dependent behind a one-to-one navigation of the updated entity.
/// </summary>
public sealed class BreakItP4FixCoverageForeignKeyTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<PassportContext> _options;

    public BreakItP4FixCoverageForeignKeyTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<PassportContext>().UseSqlite(_connection).Options;

        using PassportContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new Person { Id = 1, Name = "Ann" });
        seed.Add(new Person { Id = 2, Name = "Bob" });
        seed.Add(new Passport { Id = 1, Number = "P1", PersonId = 1 });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    [Fact]
    public async Task UpdateAsync_Of_A_Principal_Should_Not_Revert_The_Foreign_Key_Of_A_Tracked_One_To_One_Dependent()
    {
        Person ann;
        await using (PassportContext read = new(_options))
            ann = await read.People.AsNoTracking().Include(p => p.Passport).SingleAsync(p => p.Id == 1, Ct);

        Passport passport = ann.Passport!;
        ann.Name = "Anne";
        passport.PersonId = 2;

        await using (PassportContext write = new(_options))
        {
            await new Repository<Passport>(write).UpdateAsync(passport, Ct);
            await new Repository<Person>(write).UpdateAsync(ann, Ct);
        }

        await using PassportContext check = new(_options);
        (await check.People.AsNoTracking().SingleAsync(p => p.Id == 1, Ct)).Name.ShouldBe("Anne");
        (await check.Passports.AsNoTracking().SingleAsync(Ct)).PersonId.ShouldBe(2);
    }

    [Fact]
    public async Task UpdateAsync_Of_A_Principal_Without_Its_One_To_One_Dependent_Should_Save_The_Principal()
    {
        Person bob;
        await using (PassportContext read = new(_options))
            bob = await read.People.AsNoTracking().Include(p => p.Passport).SingleAsync(p => p.Id == 2, Ct);

        bob.Name = "Robert";

        await using (PassportContext write = new(_options))
            await new Repository<Person>(write).UpdateAsync(bob, Ct);

        await using PassportContext check = new(_options);
        (await check.People.AsNoTracking().SingleAsync(p => p.Id == 2, Ct)).Name.ShouldBe("Robert");
        (await check.Passports.AsNoTracking().SingleAsync(Ct)).PersonId.ShouldBe(1);
    }

    public sealed class Person
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public Passport? Passport { get; set; }
    }

    public sealed class Passport
    {
        public int Id { get; set; }

        public string Number { get; set; } = "";

        public int PersonId { get; set; }
    }

    public sealed class PassportContext(DbContextOptions<PassportContext> options) : DbContext(options)
    {
        public DbSet<Person> People => Set<Person>();

        public DbSet<Passport> Passports => Set<Passport>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Person>(person =>
            {
                person.Property(p => p.Id).ValueGeneratedNever();
                person.HasOne(p => p.Passport).WithOne().HasForeignKey<Passport>(p => p.PersonId);
            });
            modelBuilder.Entity<Passport>().Property(p => p.Id).ValueGeneratedNever();
        }
    }
}
