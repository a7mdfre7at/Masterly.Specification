using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it follow-ups of pass 6 for RepositoryBase: deleting a stale principal in a range (FQ1), a failed update
/// of a stale principal (FQ2), many-to-many links of shared-type and alternate-key join entities (FQ3), and a
/// reference moved to a principal whose generated key is 0 (FQ5).
/// </summary>
public sealed class BreakItFollowupQueryRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<FollowupContext> _sqlite;
    private readonly FailingReads _failingReads = new();

    public BreakItFollowupQueryRepositoryTests()
    {
        _connection.Open();
        _sqlite = new DbContextOptionsBuilder<FollowupContext>().UseSqlite(_connection).AddInterceptors(_failingReads).Options;

        using FollowupContext seed = new(_sqlite);
        seed.Database.EnsureCreated();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

    private static DbContextOptions<FollowupContext> InMemory() =>
        new DbContextOptionsBuilder<FollowupContext>().UseInMemoryDatabase($"breakit_followup_query_{Guid.NewGuid():N}").Options;

    private sealed class Repository<T>(DbContext context) : RepositoryBase<T>(context)
        where T : class;

    // Fails the reads whose SQL contains the given text, as a database that times out would.
    private sealed class FailingReads : DbCommandInterceptor
    {
        public string? Text { get; set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (Text is not null && command.CommandText.Contains(Text, StringComparison.Ordinal))
                throw new TimeoutException("The database did not answer.");

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private async Task<long?> ScalarAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        object? value = await command.ExecuteScalarAsync(Ct);
        return value is null or DBNull ? null : Convert.ToInt64(value);
    }

    // Stage 5 and 6; the job is on stage 5 and is read with its stage, then moved to stage 6 through its key and
    // saved, which leaves its navigation on the stale stage 5 instance, which is returned.
    private static async Task<(Stage Five, Job Job)> MoveJobOffStageAsync(DbContextOptions<FollowupContext> options, FollowupContext write)
    {
        await using (FollowupContext seed = new(options))
        {
            seed.AddRange(new Board { Id = 1, Name = "B1" }, new Board { Id = 2, Name = "B2" }, new Board { Id = 3, Name = "B3" });
            seed.AddRange(new Stage { Id = 5, Name = "Five", BoardId = 1 }, new Stage { Id = 6, Name = "Six" });
            seed.Add(new Job { Id = 1, Title = "J", StageId = 5 });
            seed.Add(new Label { Id = 1, Name = "red" });
            await seed.SaveChangesAsync(Ct);
        }

        Job job;
        await using (FollowupContext read = new(options))
            job = await read.Jobs.AsNoTracking().Include(j => j.Stage).ThenInclude(s => s!.Board).SingleAsync(Ct);

        Stage five = job.Stage.ShouldNotBeNull();
        job.StageId = 6;
        await new Repository<Job>(write).UpdateAsync(job, Ct);

        await using (FollowupContext check = new(options))
            (await check.Jobs.AsNoTracking().SingleOrDefaultAsync(Ct)).ShouldNotBeNull().StageId.ShouldBe(6);

        return (five, job);
    }

    // ------------------------------------------------------------------------------------------------------
    // FQ1. DeleteRangeAsync of a stale principal.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task DeleteRangeAsync_Of_The_Stale_Principal_Should_Not_Delete_The_Entity_Moved_Off_It_Before()
    {
        await using FollowupContext write = new(_sqlite);
        (Stage five, _) = await MoveJobOffStageAsync(_sqlite, write);

        await new Repository<Stage>(write).DeleteRangeAsync([five], Ct);

        (await ScalarAsync("select count(*) from Stages where Id = 5")).ShouldBe(0);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    [Fact]
    public async Task DeleteRangeAsync_Of_The_Stale_Principal_On_A_Provider_That_Is_Not_Relational_Should_Not_Delete_The_Entity_Moved_Off_It_Before()
    {
        DbContextOptions<FollowupContext> options = InMemory();
        await using FollowupContext write = new(options);
        (Stage five, _) = await MoveJobOffStageAsync(options, write);

        await new Repository<Stage>(write).DeleteRangeAsync([five], Ct);

        await using FollowupContext check = new(options);
        (await check.Stages.AnyAsync(s => s.Id == 5, Ct)).ShouldBeFalse();
        (await check.Jobs.AsNoTracking().SingleOrDefaultAsync(Ct)).ShouldNotBeNull().StageId.ShouldBe(6);
    }

    [Fact]
    public async Task DeleteRangeAsync_By_Specification_On_A_Provider_That_Is_Not_Relational_Should_Not_Delete_The_Entity_Moved_Off_The_Principal_Before()
    {
        DbContextOptions<FollowupContext> options = InMemory();
        await using FollowupContext write = new(options);
        await MoveJobOffStageAsync(options, write);

        (await new Repository<Stage>(write).DeleteRangeAsync(Spec.Query<Stage>().Where(s => s.Id == 5), Ct)).ShouldBe(1);

        await using FollowupContext check = new(options);
        (await check.Stages.AnyAsync(s => s.Id == 5, Ct)).ShouldBeFalse();
        (await check.Jobs.AsNoTracking().SingleOrDefaultAsync(Ct)).ShouldNotBeNull().StageId.ShouldBe(6);
    }

    // ------------------------------------------------------------------------------------------------------
    // FQ2. A failed update of the stale principal and the tracked dependent moved off it.
    // ------------------------------------------------------------------------------------------------------

    // After the failed update an unrelated save runs on the same context: it must not write the job back onto stage 5.
    private async Task AssertJobStaysMovedAsync(FollowupContext write, Job job)
    {
        string state = $"the job is {write.Entry(job).State} with StageId {write.Entry(job).Property(j => j.StageId).CurrentValue}";
        write.Entry(job).State.ShouldNotBe(EntityState.Detached, state);
        write.Entry(job).Property(j => j.StageId).CurrentValue.ShouldBe(6, state);

        await new Repository<Board>(write).AddAsync(new Board { Id = 9, Name = "B9" }, Ct);

        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6, state);
        (await ScalarAsync("select BoardId from Stages where Id = 5")).ShouldBe(1);
    }

    // Refused after the keys of tracked dependents were put back: the key and the navigation name different boards.
    [Fact]
    public async Task A_Refused_Update_Of_The_Stale_Principal_Should_Leave_The_Entity_Moved_Off_It_Where_It_Is()
    {
        await using FollowupContext write = new(_sqlite);
        (Stage five, Job job) = await MoveJobOffStageAsync(_sqlite, write);

        five.BoardId = 2;
        five.Board = new Board { Id = 3, Name = "B3" };
        await Should.ThrowAsync<InvalidOperationException>(() => new Repository<Stage>(write).UpdateAsync(five, Ct));

        await AssertJobStaysMovedAsync(write, job);
    }

    // A read that fails after the keys of tracked dependents were put back: the stored stage is read for its board key.
    [Fact]
    public async Task An_Update_Of_The_Stale_Principal_That_Failed_On_A_Read_Should_Leave_The_Entity_Moved_Off_It_Where_It_Is()
    {
        await using FollowupContext write = new(_sqlite);
        (Stage five, Job job) = await MoveJobOffStageAsync(_sqlite, write);

        five.BoardId = 2;
        _failingReads.Text = "\"Stages\"";
        await Should.ThrowAsync<TimeoutException>(() => new Repository<Stage>(write).UpdateAsync(five, Ct));
        _failingReads.Text = null;

        await AssertJobStaysMovedAsync(write, job);
    }

    // A read that fails before the keys of tracked dependents are put back: the lookup of a new many-to-many link.
    [Fact]
    public async Task An_Update_Of_The_Stale_Principal_That_Failed_Before_Restoring_Keys_Should_Leave_The_Entity_Moved_Off_It_Where_It_Is()
    {
        await using FollowupContext write = new(_sqlite);
        (Stage five, Job job) = await MoveJobOffStageAsync(_sqlite, write);

        five.Labels.Add(await write.Set<Label>().SingleAsync(Ct));
        _failingReads.Text = "\"StageLabels\"";
        await Should.ThrowAsync<TimeoutException>(() => new Repository<Stage>(write).UpdateAsync(five, Ct));
        _failingReads.Text = null;

        await AssertJobStaysMovedAsync(write, job);
    }

    // ------------------------------------------------------------------------------------------------------
    // FQ3. Both sides of a many-to-many updated on one context, with a shared-type join entity that has a
    // surrogate key, and with a join entity whose foreign keys point at alternate keys.
    // ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_Should_Not_Duplicate_A_Stored_Link_When_A_Shared_Type_Join_Entity_Has_A_Surrogate_Key(bool topicFirst)
    {
        await using (FollowupContext seed = new(_sqlite))
        {
            seed.Add(new Article { Id = 1, Title = "A", Topics = [new Topic { Id = 1, Name = "t" }] });
            await seed.SaveChangesAsync(Ct);
        }

        (await ScalarAsync("select count(*) from ArticleTopics")).ShouldBe(1);

        Article article;
        await using (FollowupContext read = new(_sqlite))
            article = await read.Articles.AsNoTracking().Include(a => a.Topics).SingleAsync(Ct);

        Topic topic = article.Topics.Single();
        article.Title = "A!";
        topic.Name = "t!";

        await using FollowupContext write = new(_sqlite);
        if (topicFirst)
        {
            await new Repository<Topic>(write).UpdateAsync(topic, Ct);
            await new Repository<Article>(write).UpdateAsync(article, Ct);
        }
        else
        {
            await new Repository<Article>(write).UpdateAsync(article, Ct);
            await new Repository<Topic>(write).UpdateAsync(topic, Ct);
        }

        (await ScalarAsync("select count(*) from ArticleTopics")).ShouldBe(1);
        (await ScalarAsync("select count(*) from Articles where Title = 'A!'")).ShouldBe(1);
        (await ScalarAsync("select count(*) from Topics where Name = 't!'")).ShouldBe(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_Should_Not_Duplicate_A_Stored_Link_When_The_Join_Entity_Points_At_Alternate_Keys(bool genreFirst)
    {
        await using (FollowupContext seed = new(_sqlite))
        {
            seed.Add(new Book { Id = 1, Isbn = "isbn-1", Title = "B", Genres = [new Genre { Id = 1, Code = "sf", Name = "g" }] });
            await seed.SaveChangesAsync(Ct);
        }

        (await ScalarAsync("select count(*) from BookGenre")).ShouldBe(1);

        Book book;
        await using (FollowupContext read = new(_sqlite))
            book = await read.Books.AsNoTracking().Include(b => b.Genres).SingleAsync(Ct);

        Genre genre = book.Genres.Single();
        book.Title = "B!";
        genre.Name = "g!";

        await using FollowupContext write = new(_sqlite);
        if (genreFirst)
        {
            await new Repository<Genre>(write).UpdateAsync(genre, Ct);
            await new Repository<Book>(write).UpdateAsync(book, Ct);
        }
        else
        {
            await new Repository<Book>(write).UpdateAsync(book, Ct);
            await new Repository<Genre>(write).UpdateAsync(genre, Ct);
        }

        (await ScalarAsync("select count(*) from BookGenre")).ShouldBe(1);
        (await ScalarAsync("select count(*) from BookGenre where BookIsbn = 'isbn-1' and GenreCode = 'sf'")).ShouldBe(1);
        (await ScalarAsync("select count(*) from Books where Title = 'B!'")).ShouldBe(1);
        (await ScalarAsync("select count(*) from Genres where Name = 'g!'")).ShouldBe(1);
    }

    // ------------------------------------------------------------------------------------------------------
    // FQ5. A reference moved through its navigation to a principal whose generated key is 0.
    // ------------------------------------------------------------------------------------------------------

    // A principal whose generated key is at its sentinel (0 by default) is one Entity Framework Core treats as not
    // saved yet, so moving the navigation onto it is not what moves the reference. Setting the key is.
    [Fact]
    public async Task UpdateAsync_Should_Save_A_Foreign_Key_Set_To_A_Principal_Whose_Generated_Key_Is_Zero()
    {
        await using (SqliteCommand command = _connection.CreateCommand())
        {
            command.CommandText = "insert into Stages (Id, Name) values (0, 'None'), (5, 'Five'); insert into Jobs (Id, Title, StageId) values (1, 'J', 5);";
            await command.ExecuteNonQueryAsync(Ct);
        }

        Job job;
        await using (FollowupContext read = new(_sqlite))
            job = await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(Ct);

        job.StageId = 0;

        await using FollowupContext write = new(_sqlite);
        await new Repository<Job>(write).UpdateAsync(job, Ct);

        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(0);
    }

    // With another sentinel configured, 0 is a key like any other, and the navigation moves the reference onto it.
    [Fact]
    public async Task UpdateAsync_Should_Save_A_Reference_Moved_To_A_Principal_Whose_Generated_Key_Is_Zero_When_That_Key_Is_Not_The_Sentinel()
    {
        await using (SqliteCommand command = _connection.CreateCommand())
        {
            command.CommandText = "insert into Rooms (Id, Name) values (0, 'None'), (5, 'Five'); insert into Seats (Id, RoomId) values (1, 5);";
            await command.ExecuteNonQueryAsync(Ct);
        }

        Seat seat;
        Room none;
        await using (FollowupContext read = new(_sqlite))
        {
            seat = await read.Seats.AsNoTracking().Include(s => s.Room).SingleAsync(Ct);
            none = await read.Rooms.AsNoTracking().SingleAsync(r => r.Id == 0, Ct);
        }

        seat.Room = none;

        await using FollowupContext write = new(_sqlite);
        await new Repository<Seat>(write).UpdateAsync(seat, Ct);

        (await ScalarAsync("select RoomId from Seats where Id = 1")).ShouldBe(0);
    }

    // ------------------------------------------------------------------------------------------------------
    // Model
    // ------------------------------------------------------------------------------------------------------

    public sealed class Board
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Stage
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int? BoardId { get; set; }

        public Board? Board { get; set; }

        public List<Label> Labels { get; set; } = [];
    }

    public sealed class Label
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Job
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int StageId { get; set; }

        public Stage? Stage { get; set; }
    }

    public sealed class Topic
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Article> Articles { get; set; } = [];
    }

    public sealed class Article
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public List<Topic> Topics { get; set; } = [];
    }

    public sealed class Genre
    {
        public int Id { get; set; }

        public string Code { get; set; } = "";

        public string Name { get; set; } = "";

        public List<Book> Books { get; set; } = [];
    }

    public sealed class Book
    {
        public int Id { get; set; }

        public string Isbn { get; set; } = "";

        public string Title { get; set; } = "";

        public List<Genre> Genres { get; set; } = [];
    }

    public sealed class BookGenre
    {
        public int Id { get; set; }

        public string BookIsbn { get; set; } = "";

        public string GenreCode { get; set; } = "";
    }

    public sealed class Room
    {
        public int Id { get; set; } = -1;

        public string Name { get; set; } = "";
    }

    public sealed class Seat
    {
        public int Id { get; set; }

        public int RoomId { get; set; }

        public Room? Room { get; set; }
    }

    public sealed class FollowupContext(DbContextOptions<FollowupContext> options) : DbContext(options)
    {
        public DbSet<Board> Boards => Set<Board>();

        public DbSet<Stage> Stages => Set<Stage>();

        public DbSet<Job> Jobs => Set<Job>();

        public DbSet<Article> Articles => Set<Article>();

        public DbSet<Topic> Topics => Set<Topic>();

        public DbSet<Book> Books => Set<Book>();

        public DbSet<Genre> Genres => Set<Genre>();

        public DbSet<Room> Rooms => Set<Room>();

        public DbSet<Seat> Seats => Set<Seat>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Board>().Property(b => b.Id).ValueGeneratedNever();
            modelBuilder.Entity<Stage>(stage =>
            {
                stage.HasOne(s => s.Board).WithMany().HasForeignKey(s => s.BoardId);
                stage.HasMany(s => s.Labels).WithMany().UsingEntity("StageLabels");
            });
            modelBuilder.Entity<Label>().Property(l => l.Id).ValueGeneratedNever();
            modelBuilder.Entity<Topic>().Property(t => t.Id).ValueGeneratedNever();
            modelBuilder.Entity<Article>(article =>
            {
                article.Property(a => a.Id).ValueGeneratedNever();
                article.HasMany(a => a.Topics).WithMany(t => t.Articles).UsingEntity<Dictionary<string, object>>(
                    "ArticleTopics",
                    right => right.HasOne<Topic>().WithMany().HasForeignKey("TopicId"),
                    left => left.HasOne<Article>().WithMany().HasForeignKey("ArticleId"),
                    join =>
                    {
                        join.Property<int>("Id");
                        join.HasKey("Id");
                    });
            });
            modelBuilder.Entity<Genre>().Property(g => g.Id).ValueGeneratedNever();
            modelBuilder.Entity<Room>().Property(r => r.Id).HasSentinel(-1);
            modelBuilder.Entity<Seat>(seat =>
            {
                seat.Property(s => s.Id).ValueGeneratedNever();
                seat.HasOne(s => s.Room).WithMany().HasForeignKey(s => s.RoomId);
            });
            modelBuilder.Entity<Book>(book =>
            {
                book.Property(b => b.Id).ValueGeneratedNever();
                book.HasMany(b => b.Genres).WithMany(g => g.Books).UsingEntity<BookGenre>(
                    right => right.HasOne<Genre>().WithMany().HasForeignKey(bg => bg.GenreCode).HasPrincipalKey(g => g.Code),
                    left => left.HasOne<Book>().WithMany().HasForeignKey(bg => bg.BookIsbn).HasPrincipalKey(b => b.Isbn),
                    join => join.HasKey(bg => bg.Id));
            });
            modelBuilder.Entity<Job>(job =>
            {
                job.Property(j => j.Id).ValueGeneratedNever();
                job.HasOne(j => j.Stage).WithMany().HasForeignKey(j => j.StageId);
            });
        }
    }
}
