using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 4: attacks on the pass-3 fix that chooses between a foreign key and its navigation.
/// A failing test is a defect.
/// </summary>
public sealed class BreakItP4ForeignKeyAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<LibContext> _options;

    public BreakItP4ForeignKeyAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<LibContext>().UseSqlite(_connection).Options;

        using LibContext seed = new(_options);
        seed.Database.EnsureCreated();
        Author ann = new() { Id = 1, Name = "Ann" };
        Author bob = new() { Id = 2, Name = "Bob" };
        seed.AddRange(ann, bob);
        seed.Add(new Book { Id = 1, Title = "First", Author = ann });
        seed.Add(new Review { Id = 1, Text = "Good", Author = ann });
        Vault vault = new() { Id = [1, 2, 3], Name = "V1" };
        seed.Add(vault);
        seed.Add(new Vault { Id = [9, 9, 9], Name = "V2" });
        seed.Add(new Secret { Id = 1, Text = "s", VaultId = [1, 2, 3] });
        seed.Add(new Team { Id = 1, Name = "Red" });
        seed.Add(new Team { Id = 2, Name = "Blue" });
        seed.Add(new Member { Id = 1, Name = "Mo", TeamId = 1 });
        seed.Add(new Category { Id = 1, Name = "Root" });
        seed.Add(new Category { Id = 2, Name = "Other" });
        seed.Add(new Category { Id = 3, Name = "Leaf", ParentId = 1 });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    private async Task<int?> BookAuthorIdAsync()
    {
        await using LibContext check = new(_options);
        return await check.Books.Select(b => EF.Property<int?>(b, "AuthorId")).SingleAsync(Ct);
    }

    // 1. The foreign key is a shadow property (a navigation without a key property, the usual shape of an
    //    aggregate). A detached entity never carries it, so it always differs from the stored value.

    [Fact]
    public async Task UpdateAsync_Should_Keep_A_Shadow_Foreign_Key_Of_An_Entity_Read_With_Its_Principal()
    {
        Book book;
        await using (LibContext read = new(_options))
            book = await read.Books.AsNoTracking().Include(b => b.Author).SingleAsync(Ct);

        book.Title = "Renamed";

        await using (LibContext write = new(_options))
            await new Repository<Book>(write).UpdateAsync(book, Ct);

        (await BookAuthorIdAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Reference_Moved_To_Another_Row_When_The_Foreign_Key_Is_A_Shadow_Property()
    {
        Book book;
        await using (LibContext read = new(_options))
            book = await read.Books.AsNoTracking().Include(b => b.Author).SingleAsync(Ct);

        book.Author = new Author { Id = 2, Name = "Bob" };

        await using (LibContext write = new(_options))
            await new Repository<Book>(write).UpdateAsync(book, Ct);

        (await BookAuthorIdAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task UpdateAsync_Should_Keep_A_Required_Shadow_Foreign_Key_Of_An_Entity_Read_With_Its_Principal()
    {
        Review review;
        await using (LibContext read = new(_options))
            review = await read.Reviews.AsNoTracking().Include(r => r.Author).SingleAsync(Ct);

        review.Text = "Better";

        await using (LibContext write = new(_options))
            await new Repository<Review>(write).UpdateAsync(review, Ct);

        await using LibContext check = new(_options);
        (await check.Reviews.Select(r => EF.Property<int>(r, "AuthorId")).SingleAsync(Ct)).ShouldBe(1);
        (await check.Reviews.Select(r => r.Text).SingleAsync(Ct)).ShouldBe("Better");
    }

    // 2. The foreign key is a byte array: two arrays with the same bytes are not Equals.

    [Fact]
    public async Task UpdateAsync_Should_Accept_An_Unchanged_Binary_Foreign_Key_Of_An_Entity_Read_With_Its_Principal()
    {
        Secret secret;
        await using (LibContext read = new(_options))
            secret = await read.Secrets.AsNoTracking().Include(s => s.Vault).SingleAsync(Ct);

        secret.Text = "changed";

        await using (LibContext write = new(_options))
            await new Repository<Secret>(write).UpdateAsync(secret, Ct);

        await using LibContext check = new(_options);
        Secret saved = await check.Secrets.AsNoTracking().SingleAsync(Ct);
        saved.Text.ShouldBe("changed");
        saved.VaultId.ShouldBe([1, 2, 3]);
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Changed_Binary_Foreign_Key_Over_A_Stale_Navigation()
    {
        Secret secret;
        await using (LibContext read = new(_options))
            secret = await read.Secrets.AsNoTracking().Include(s => s.Vault).SingleAsync(Ct);

        secret.VaultId = [9, 9, 9];

        await using (LibContext write = new(_options))
            await new Repository<Secret>(write).UpdateAsync(secret, Ct);

        await using LibContext check = new(_options);
        (await check.Secrets.AsNoTracking().SingleAsync(Ct)).VaultId.ShouldBe([9, 9, 9]);
    }

    // 3. The stale principal is itself saved through the same context (a scoped context, two repositories).

    [Fact]
    public async Task UpdateAsync_Should_Keep_A_Changed_Foreign_Key_When_The_Stale_Principal_Was_Updated_First()
    {
        Team team;
        await using (LibContext read = new(_options))
            team = await read.Teams.AsNoTracking().Include(t => t.Members).SingleAsync(t => t.Id == 1, Ct);

        Member member = team.Members.Single();
        member.Team.ShouldBeSameAs(team);

        team.Name = "Crimson";
        member.TeamId = 2;

        await using (LibContext write = new(_options))
        {
            await new Repository<Team>(write).UpdateAsync(team, Ct);
            await new Repository<Member>(write).UpdateAsync(member, Ct);
        }

        await using LibContext check = new(_options);
        (await check.Members.AsNoTracking().SingleAsync(Ct)).TeamId.ShouldBe(2);
    }

    [Fact]
    public async Task UpdateAsync_Of_The_Stale_Principal_Should_Not_Revert_A_Foreign_Key_Saved_Before_It()
    {
        Team team;
        await using (LibContext read = new(_options))
            team = await read.Teams.AsNoTracking().Include(t => t.Members).SingleAsync(t => t.Id == 1, Ct);

        Member member = team.Members.Single();
        team.Name = "Crimson";
        member.TeamId = 2;

        await using (LibContext write = new(_options))
        {
            await new Repository<Member>(write).UpdateAsync(member, Ct);

            await using (LibContext between = new(_options))
                (await between.Members.AsNoTracking().SingleAsync(Ct)).TeamId.ShouldBe(2);

            await new Repository<Team>(write).UpdateAsync(team, Ct);
        }

        await using LibContext check = new(_options);
        (await check.Teams.AsNoTracking().SingleAsync(t => t.Id == 1, Ct)).Name.ShouldBe("Crimson");
        (await check.Members.AsNoTracking().SingleAsync(Ct)).TeamId.ShouldBe(2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateRangeAsync_Should_Keep_A_Changed_Foreign_Key_When_The_Stale_Principal_Is_In_The_Same_Range(bool parentFirst)
    {
        Category root;
        await using (LibContext read = new(_options))
            root = await read.Categories.AsNoTracking().Include(c => c.Children).SingleAsync(c => c.Id == 1, Ct);

        Category leaf = root.Children.Single();
        leaf.Parent.ShouldBeSameAs(root);

        root.Name = "Root renamed";
        leaf.ParentId = 2;

        await using (LibContext write = new(_options))
            await new Repository<Category>(write).UpdateRangeAsync(parentFirst ? [root, leaf] : [leaf, root], Ct);

        await using LibContext check = new(_options);
        (await check.Categories.AsNoTracking().SingleAsync(c => c.Id == 3, Ct)).ParentId.ShouldBe(2);
    }

    // Control: the same range without a stale navigation in play.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Changed_Foreign_Key_Over_A_Stale_Navigation_On_Its_Own()
    {
        Category root;
        await using (LibContext read = new(_options))
            root = await read.Categories.AsNoTracking().Include(c => c.Children).SingleAsync(c => c.Id == 1, Ct);

        Category leaf = root.Children.Single();
        leaf.ParentId = 2;

        await using (LibContext write = new(_options))
            await new Repository<Category>(write).UpdateAsync(leaf, Ct);

        await using LibContext check = new(_options);
        (await check.Categories.AsNoTracking().SingleAsync(c => c.Id == 3, Ct)).ParentId.ShouldBe(2);
    }

    // 4. The update that was refused with an exception must not be saved by the next save of the context.

    [Fact]
    public async Task UpdateAsync_That_Threw_Should_Not_Be_Saved_By_The_Next_Operation_On_The_Context()
    {
        Member member;
        await using (LibContext read = new(_options))
            member = await read.Members.AsNoTracking().Include(m => m.Team).SingleAsync(Ct);

        member.Name = "Rejected";
        member.TeamId = 2;
        member.Team = new Team { Id = 3, Name = "Nowhere" };

        await using (LibContext write = new(_options))
        {
            await Should.ThrowAsync<InvalidOperationException>(() => new Repository<Member>(write).UpdateAsync(member, Ct));
            await new Repository<Team>(write).AddAsync(new Team { Id = 9, Name = "Unrelated" }, Ct);
        }

        await using LibContext check = new(_options);
        Member saved = await check.Members.AsNoTracking().SingleAsync(Ct);
        saved.Name.ShouldBe("Mo");
        saved.TeamId.ShouldBe(1);
    }

    public sealed class Author
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Book
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public Author? Author { get; set; }
    }

    public sealed class Review
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public Author Author { get; set; } = null!;
    }

    public sealed class Vault
    {
        public byte[] Id { get; set; } = [];

        public string Name { get; set; } = "";
    }

    public sealed class Secret
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public byte[] VaultId { get; set; } = [];

        public Vault? Vault { get; set; }
    }

    public sealed class Team
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Member> Members { get; set; } = [];
    }

    public sealed class Member
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int TeamId { get; set; }

        public Team? Team { get; set; }
    }

    public sealed class Category
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int? ParentId { get; set; }

        public Category? Parent { get; set; }

        public List<Category> Children { get; set; } = [];
    }

    public sealed class LibContext(DbContextOptions<LibContext> options) : DbContext(options)
    {
        public DbSet<Book> Books => Set<Book>();

        public DbSet<Review> Reviews => Set<Review>();

        public DbSet<Secret> Secrets => Set<Secret>();

        public DbSet<Team> Teams => Set<Team>();

        public DbSet<Member> Members => Set<Member>();

        public DbSet<Category> Categories => Set<Category>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Author>().Property(a => a.Id).ValueGeneratedNever();
            modelBuilder.Entity<Book>(book =>
            {
                book.Property(b => b.Id).ValueGeneratedNever();
                book.HasOne(b => b.Author).WithMany();
            });
            modelBuilder.Entity<Review>(review =>
            {
                review.Property(r => r.Id).ValueGeneratedNever();
                review.HasOne(r => r.Author).WithMany().IsRequired();
            });
            modelBuilder.Entity<Vault>().Property(v => v.Id).ValueGeneratedNever();
            modelBuilder.Entity<Secret>(secret =>
            {
                secret.Property(s => s.Id).ValueGeneratedNever();
                secret.HasOne(s => s.Vault).WithMany().HasForeignKey(s => s.VaultId);
            });
            modelBuilder.Entity<Team>().Property(t => t.Id).ValueGeneratedNever();
            modelBuilder.Entity<Member>(member =>
            {
                member.Property(m => m.Id).ValueGeneratedNever();
                member.HasOne(m => m.Team).WithMany(t => t.Members).HasForeignKey(m => m.TeamId);
            });
            modelBuilder.Entity<Category>(category =>
            {
                category.Property(c => c.Id).ValueGeneratedNever();
                category.HasOne(c => c.Parent).WithMany(c => c.Children).HasForeignKey(c => c.ParentId);
            });
        }
    }
}
