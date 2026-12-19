using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 2: GetByIdAsync over keys of several shapes. A failing test is a defect.
/// </summary>
public sealed class BreakItP2GetByIdTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<KeysContext> _options;

    public BreakItP2GetByIdTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<KeysContext>().UseSqlite(_connection).Options;

        using KeysContext seed = new(_options);
        seed.Database.EnsureCreated();
        seed.Add(new LongKeyed { Id = 5, Name = "five" });
        seed.Add(new ClassKeyed { Id = new Slug("abc"), Name = "abc" });
        seed.Add(new RecordKeyed { Id = new Sku(9), Name = "nine" });
        ShadowKeyed shadow = new() { Name = "shadow" };
        seed.Add(shadow);
        seed.Entry(shadow).Property("Key").CurrentValue = 42;
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private sealed class UntrackedRepository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class
    {
        protected override IQueryable<T> Source => base.Source.AsNoTracking();
    }

    [Fact]
    public async Task GetByIdAsync_Should_Find_By_A_Long_Key_Given_As_Long()
    {
        await using KeysContext db = new(_options);
        (await new Repository<LongKeyed>(db).GetByIdAsync(5L, Ct)).ShouldNotBeNull().Name.ShouldBe("five");
    }

    [Fact]
    public async Task GetByIdAsync_Should_Find_By_A_Long_Key_Given_As_Int()
    {
        await using KeysContext db = new(_options);
        (await new Repository<LongKeyed>(db).GetByIdAsync(5, Ct)).ShouldNotBeNull().Name.ShouldBe("five");
    }

    [Fact]
    public async Task GetByIdAsync_Should_Find_By_A_Class_Key_With_A_Converter()
    {
        await using KeysContext db = new(_options);
        (await db.Set<ClassKeyed>().FindAsync([new Slug("abc")], Ct)).ShouldNotBeNull();
        db.ChangeTracker.Clear();

        (await new Repository<ClassKeyed>(db).GetByIdAsync(new Slug("abc"), Ct)).ShouldNotBeNull().Name.ShouldBe("abc");
    }

    [Fact]
    public async Task GetByIdAsync_Should_Find_By_A_Record_Struct_Key_With_A_Converter()
    {
        await using KeysContext db = new(_options);
        (await new Repository<RecordKeyed>(db).GetByIdAsync(new Sku(9), Ct)).ShouldNotBeNull().Name.ShouldBe("nine");
    }

    [Fact]
    public async Task GetByIdAsync_Should_Find_By_A_Shadow_Key()
    {
        await using KeysContext db = new(_options);
        (await new Repository<ShadowKeyed>(db).GetByIdAsync(42, Ct)).ShouldNotBeNull().Name.ShouldBe("shadow");
    }

    [Fact]
    public async Task GetByIdAsync_Should_Return_The_Tracked_Instance_With_Its_Pending_Changes()
    {
        await using KeysContext db = new(_options);
        Repository<LongKeyed> repository = new(db);

        LongKeyed first = (await repository.GetByIdAsync(5L, Ct)).ShouldNotBeNull();
        first.Name = "edited";

        (await repository.GetByIdAsync(5L, Ct)).ShouldBeSameAs(first);
    }

    [Fact]
    public async Task GetByIdAsync_Should_Not_Track_When_Source_Does_Not()
    {
        await using KeysContext db = new(_options);

        (await new UntrackedRepository<LongKeyed>(db).GetByIdAsync(5L, Ct)).ShouldNotBeNull();
        db.ChangeTracker.Entries().ShouldBeEmpty();
    }

    public sealed class LongKeyed
    {
        public long Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Slug(string value)
    {
        public string Value { get; } = value;

        public override bool Equals(object? obj) => obj is Slug other && other.Value == Value;

        public override int GetHashCode() => Value.GetHashCode();
    }

    public sealed class ClassKeyed
    {
        public Slug Id { get; set; } = new("");

        public string Name { get; set; } = "";
    }

    public readonly record struct Sku(int Value);

    public sealed class RecordKeyed
    {
        public Sku Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class ShadowKeyed
    {
        public string Name { get; set; } = "";
    }

    public sealed class KeysContext(DbContextOptions<KeysContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<LongKeyed>().Property(e => e.Id).ValueGeneratedNever();
            modelBuilder.Entity<ClassKeyed>().Property(e => e.Id).HasConversion(id => id.Value, value => new Slug(value));
            modelBuilder.Entity<RecordKeyed>().Property(e => e.Id).HasConversion(id => id.Value, value => new Sku(value)).ValueGeneratedNever();
            modelBuilder.Entity<ShadowKeyed>(entity =>
            {
                entity.Property<int>("Key").ValueGeneratedNever();
                entity.HasKey("Key");
            });
        }
    }
}
