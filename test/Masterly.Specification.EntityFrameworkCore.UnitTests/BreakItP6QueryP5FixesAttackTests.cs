using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 6: attacks on the pass-5 fixes of UpdateAsync / UpdateRangeAsync. A failing test is a defect;
/// tests named Control_ pin the behaviour the attack is compared with.
/// </summary>
public sealed class BreakItP6QueryP5FixesAttackTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<P6Context> _options;
    private readonly FailingReads _failingReads = new();

    public BreakItP6QueryP5FixesAttackTests()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<P6Context>().UseSqlite(_connection).AddInterceptors(_failingReads).Options;

        using P6Context seed = new(_options);
        seed.Database.EnsureCreated();

        seed.AddRange(new Writer { Id = 1, Name = "W1" }, new Writer { Id = 2, Name = "W2" }, new Writer { Id = 3, Name = "W3" });
        Label red = new() { Id = 1, Name = "red" };
        Label blue = new() { Id = 2, Name = "blue" };
        Label green = new() { Id = 3, Name = "green" };
        seed.AddRange(red, blue, green);
        seed.Add(new Post { Id = 1, Title = "Hello", WriterId = 1, Labels = [red, blue] });

        seed.AddRange(new Company { Id = 1, Name = "C1" }, new Company { Id = 2, Name = "C2" }, new Company { Id = 3, Name = "C3" });
        seed.Add(new Department { Id = 1, Name = "D1", CompanyId = 1, Badges = [new Badge { Id = 1, Text = "one" }] });
        seed.Add(new Department { Id = 2, Name = "D2", CompanyId = 1, Badges = [new Badge { Id = 7, Text = "seven" }] });
        seed.Add(new Employee { Id = 1, Name = "E1", DepartmentId = 1 });
        seed.Add(new Employee { Id = 2, Name = "E2", DepartmentId = 1 });
        seed.Add(new Desk { Id = 1, DepartmentId = 1 });

        seed.Add(new Shop
        {
            Id = 1, Name = "Shop",
            Place = new Place { Street = "Main St" },
            Contact = new Contact { Phone = "555" }
        });

        seed.AddRange(new Country { Id = 7, Name = "Jordan" }, new Country { Id = 8, Name = "Egypt" });
        seed.SaveChanges();

        seed.Add(new Order { Id = 1, Title = "First", Address = new Address { City = "Amman", CountryId = 7 } });
        seed.SaveChanges();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _connection.Dispose();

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

    private async Task<string?> TextAsync(string sql)
    {
        await using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = sql;
        object? value = await command.ExecuteScalarAsync(Ct);
        return value is null or DBNull ? null : Convert.ToString(value);
    }

    // ------------------------------------------------------------------------------------------------------
    // 1. A refused update leaves the join entry of a many-to-many link tracked as added.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_Refused_Update_Should_Not_Leave_Its_New_Many_To_Many_Link_To_Be_Saved_By_The_Next_Operation()
    {
        Post post;
        Label green;
        await using (P6Context read = new(_options))
        {
            post = await read.Posts.AsNoTracking().Include(p => p.Writer).Include(p => p.Labels).SingleAsync(Ct);
            green = await read.Labels.AsNoTracking().SingleAsync(l => l.Id == 3, Ct);
        }

        await using P6Context write = new(_options);

        // The other side is updated first on the same context, so it is tracked.
        green.Name = "green!";
        await new Repository<Label>(write).UpdateAsync(green, Ct);

        // The post gets a new link to it, and a foreign key and a navigation changed to different rows: refused.
        post.Labels.Add(green);
        post.WriterId = 2;
        post.Writer = new Writer { Id = 3, Name = "W3" };
        await Should.ThrowAsync<InvalidOperationException>(() => new Repository<Post>(write).UpdateAsync(post, Ct));

        (await ScalarAsync("select count(*) from LabelPost where PostsId = 1")).ShouldBe(2);

        // The next operation on the context saves something unrelated.
        await new Repository<Writer>(write).AddAsync(new Writer { Id = 9, Name = "W9" }, Ct);

        (await ScalarAsync("select WriterId from Posts where Id = 1")).ShouldBe(1);
        (await ScalarAsync("select count(*) from LabelPost where PostsId = 1")).ShouldBe(2);
    }

    // Control: without the refusal the new link is saved, so the link above is the refused update's.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_New_Many_To_Many_Link_To_A_Tracked_Entity()
    {
        Post post;
        Label green;
        await using (P6Context read = new(_options))
        {
            post = await read.Posts.AsNoTracking().Include(p => p.Writer).Include(p => p.Labels).SingleAsync(Ct);
            green = await read.Labels.AsNoTracking().SingleAsync(l => l.Id == 3, Ct);
        }

        await using P6Context write = new(_options);
        green.Name = "green!";
        await new Repository<Label>(write).UpdateAsync(green, Ct);

        post.Labels.Add(green);
        await new Repository<Post>(write).UpdateAsync(post, Ct);

        (await ScalarAsync("select count(*) from LabelPost where PostsId = 1")).ShouldBe(3);
    }

    // A stored link: the join entry stays added when the read that checks it fails, and the next save inserts it again.
    [Fact]
    public async Task An_Update_That_Failed_While_Checking_A_Stored_Link_Should_Not_Break_The_Next_Operation()
    {
        Post post;
        await using (P6Context read = new(_options))
            post = await read.Posts.AsNoTracking().Include(p => p.Labels).SingleAsync(Ct);

        await using P6Context write = new(_options);
        Label red = post.Labels.Single(l => l.Id == 1);
        red.Name = "red!";
        await new Repository<Label>(write).UpdateAsync(red, Ct);
        write.ChangeTracker.Clear();
        await new Repository<Label>(write).UpdateAsync(red, Ct);

        _failingReads.Text = "LabelPost";
        await Should.ThrowAsync<TimeoutException>(() => new Repository<Post>(write).UpdateAsync(post, Ct));
        _failingReads.Text = null;

        write.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ShouldBeEmpty();
        await new Repository<Writer>(write).AddAsync(new Writer { Id = 9, Name = "W9" }, Ct);
    }

    // ------------------------------------------------------------------------------------------------------
    // 2. A refused update of a principal and the dependents the context tracks.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_Refused_Update_Should_Leave_Tracked_Dependents_With_Pending_Changes_In_The_Context()
    {
        Department department;
        await using (P6Context read = new(_options))
            department = await read.Departments.AsNoTracking().Include(d => d.Company).SingleAsync(d => d.Id == 1, Ct);

        await using P6Context write = new(_options);

        // The unit of work has loaded an employee of the department and changed it.
        Employee employee = await write.Employees.SingleAsync(e => e.Id == 1, Ct);
        employee.Name = "Renamed";

        department.CompanyId = 2;
        department.Company = new Company { Id = 3, Name = "C3" };
        await Should.ThrowAsync<InvalidOperationException>(() => new Repository<Department>(write).UpdateAsync(department, Ct));

        string state = $"the employee is {write.Entry(employee).State} after the refused update";

        await write.SaveChangesAsync(Ct);
        (await TextAsync("select Name from Employees where Id = 1")).ShouldBe("Renamed", state);
    }

    // Control: without the update of the department the employee is saved.
    [Fact]
    public async Task Control_A_Tracked_Employee_Is_Saved()
    {
        await using P6Context write = new(_options);
        Employee employee = await write.Employees.SingleAsync(e => e.Id == 1, Ct);
        employee.Name = "Renamed";

        await write.SaveChangesAsync(Ct);
        (await TextAsync("select Name from Employees where Id = 1")).ShouldBe("Renamed");
    }

    [Fact]
    public async Task An_Update_Refused_For_An_Owned_Item_Should_Not_Move_A_Tracked_Dependent_Back()
    {
        Department department;
        await using (P6Context read = new(_options))
            department = await read.Departments.AsNoTracking().Include(d => d.Desks).SingleAsync(d => d.Id == 1, Ct);

        await using P6Context write = new(_options);

        // Department 2 is tracked with its badge 7.
        (await write.Departments.SingleAsync(d => d.Id == 2, Ct)).Badges.Single().Id.ShouldBe(7);

        // The desk moves to department 2 through its key and is saved.
        Desk desk = department.Desks.Single();
        desk.DepartmentId = 2;
        await new Repository<Desk>(write).UpdateAsync(desk, Ct);
        (await ScalarAsync("select DepartmentId from Desks where Id = 1")).ShouldBe(2);

        // The stale department still lists the desk, and gets a badge keyed like the tracked one: refused.
        department.Badges.Add(new Badge { Id = 7, Text = "mine" });
        await Should.ThrowAsync<DbUpdateException>(() => new Repository<Department>(write).UpdateAsync(department, Ct));

        await new Repository<Writer>(write).AddAsync(new Writer { Id = 9, Name = "W9" }, Ct);
        (await ScalarAsync("select DepartmentId from Desks where Id = 1")).ShouldBe(2);
    }

    // The same when the read that compares the department's reference fails.
    [Fact]
    public async Task An_Update_That_Failed_On_A_Read_Should_Leave_A_Tracked_Dependent_Where_It_Is()
    {
        Department department;
        await using (P6Context read = new(_options))
            department = await read.Departments.AsNoTracking().Include(d => d.Desks).Include(d => d.Company).SingleAsync(d => d.Id == 1, Ct);

        await using P6Context write = new(_options);

        Desk desk = department.Desks.Single();
        desk.DepartmentId = 2;
        await new Repository<Desk>(write).UpdateAsync(desk, Ct);
        (await ScalarAsync("select DepartmentId from Desks where Id = 1")).ShouldBe(2);

        department.CompanyId = 2;
        _failingReads.Text = "\"Departments\"";
        await Should.ThrowAsync<TimeoutException>(() => new Repository<Department>(write).UpdateAsync(department, Ct));
        _failingReads.Text = null;

        await new Repository<Writer>(write).AddAsync(new Writer { Id = 9, Name = "W9" }, Ct);
        (await ScalarAsync("select DepartmentId from Desks where Id = 1")).ShouldBe(2);
    }

    // Control: the same update without the clashing badge leaves the tracked employee where it is.
    [Fact]
    public async Task Control_UpdateAsync_Leaves_The_Foreign_Key_Of_A_Tracked_Dependent()
    {
        Department department;
        await using (P6Context read = new(_options))
            department = await read.Departments.AsNoTracking().Include(d => d.Desks).SingleAsync(d => d.Id == 1, Ct);

        await using P6Context write = new(_options);
        (await write.Departments.SingleAsync(d => d.Id == 2, Ct)).Badges.Single().Id.ShouldBe(7);
        Desk desk = department.Desks.Single();
        desk.DepartmentId = 2;
        await new Repository<Desk>(write).UpdateAsync(desk, Ct);

        department.Badges.Add(new Badge { Id = 8, Text = "mine" });
        await new Repository<Department>(write).UpdateAsync(department, Ct);
        (await ScalarAsync("select DepartmentId from Desks where Id = 1")).ShouldBe(2);
        (await ScalarAsync("select count(*) from DepartmentBadges where DepartmentId = 1")).ShouldBe(2);
    }

    // ------------------------------------------------------------------------------------------------------
    // 3. An update that fails while clearing owned references.
    // ------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("Place_Street", "ShopContacts")]
    [InlineData("ShopContacts", "Place_Street")]
    public async Task An_Update_That_Failed_While_Clearing_Owned_References_Should_Not_Delete_Them_On_The_Next_Operation(string failing, string other)
    {
        Shop shop;
        await using (P6Context read = new(_options))
            shop = await read.Shops.AsNoTracking().SingleAsync(Ct);

        shop.Place = null;
        shop.Contact = null;

        await using P6Context write = new(_options);

        _failingReads.Text = failing;
        await Should.ThrowAsync<TimeoutException>(() => new Repository<Shop>(write).UpdateAsync(shop, Ct));
        _failingReads.Text = null;
        other.ShouldNotBeNull();

        string left = string.Join(", ", write.ChangeTracker.Entries().Select(e => $"{e.Metadata.DisplayName()}:{e.State}"));

        await new Repository<Writer>(write).AddAsync(new Writer { Id = 9, Name = "W9" }, Ct);

        (await TextAsync("select Place_Street from Shops where Id = 1")).ShouldBe("Main St", left);
        (await ScalarAsync("select count(*) from ShopContacts")).ShouldBe(1, left);
    }

    // ------------------------------------------------------------------------------------------------------
    // 4. Owned entity as the dependent: values changed with a key changed over a tracked stale principal.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Value_And_A_Changed_Key_Of_An_Owned_Entity_When_The_Stale_Principal_Was_Updated_First()
    {
        Order order;
        await using (P6Context read = new(_options))
            order = await read.Orders.AsNoTracking().Include(o => o.Address!.Country).SingleAsync(Ct);

        Country jordan = order.Address.ShouldNotBeNull().Country.ShouldNotBeNull();
        jordan.Name = "Jordan!";
        order.Address.City = "Cairo";
        order.Address.CountryId = 8;

        await using P6Context write = new(_options);
        await new Repository<Country>(write).UpdateAsync(jordan, Ct);
        await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await TextAsync("select Address_City || '/' || Address_CountryId from Orders where Id = 1")).ShouldBe("Cairo/8");
    }

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Key_Of_An_Owned_Entity_Changed_To_Zero_When_That_Principal_Exists()
    {
        await using (P6Context seed = new(_options))
        {
            seed.Add(new Country { Id = 0, Name = "Nowhere" });
            await seed.SaveChangesAsync(Ct);
        }

        Order order;
        await using (P6Context read = new(_options))
            order = await read.Orders.AsNoTracking().Include(o => o.Address!.Country).SingleAsync(Ct);

        order.Address.ShouldNotBeNull().CountryId = 0;

        await using P6Context write = new(_options);
        await new Repository<Order>(write).UpdateAsync(order, Ct);

        (await ScalarAsync("select Address_CountryId from Orders where Id = 1")).ShouldBe(0);
    }

    // ------------------------------------------------------------------------------------------------------
    // 5. A reference moved to a principal whose generated key is 0.
    // ------------------------------------------------------------------------------------------------------

    // ------------------------------------------------------------------------------------------------------
    // 6. A foreign key saved over a stale navigation, and the stale principal updated afterwards.
    // ------------------------------------------------------------------------------------------------------

    private async Task SeedJobAsync()
    {
        await using P6Context seed = new(_options);
        seed.AddRange(new Stage { Id = 5, Name = "Five" }, new Stage { Id = 6, Name = "Six" });
        seed.Add(new Job { Id = 1, Title = "J", StageId = 5 });
        await seed.SaveChangesAsync(Ct);
    }

    [Fact]
    public async Task UpdateAsync_Of_The_Stale_Principal_Should_Not_Revert_A_Foreign_Key_Saved_Before_It()
    {
        await SeedJobAsync();

        Job job;
        await using (P6Context read = new(_options))
            job = await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(Ct);

        Stage five = job.Stage.ShouldNotBeNull();
        job.StageId = 6;
        five.Name = "Five!";

        await using P6Context write = new(_options);
        await new Repository<Job>(write).UpdateAsync(job, Ct);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);

        await new Repository<Stage>(write).UpdateAsync(five, Ct);

        (await TextAsync("select Name from Stages where Id = 5")).ShouldBe("Five!");
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    // Control: the other order, which pass 5 covers.
    [Fact]
    public async Task Control_UpdateAsync_Saves_A_Changed_Foreign_Key_When_The_Stale_Principal_Was_Updated_First()
    {
        await SeedJobAsync();

        Job job;
        await using (P6Context read = new(_options))
            job = await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(Ct);

        Stage five = job.Stage.ShouldNotBeNull();
        job.StageId = 6;
        five.Name = "Five!";

        await using P6Context write = new(_options);
        await new Repository<Stage>(write).UpdateAsync(five, Ct);
        await new Repository<Job>(write).UpdateAsync(job, Ct);

        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    // The job is moved off stage 5, then stage 5 is deleted on the same context.
    [Fact]
    public async Task DeleteAsync_Of_The_Stale_Principal_Should_Not_Delete_The_Entity_Moved_Off_It_Before()
    {
        await SeedJobAsync();

        Job job;
        await using (P6Context read = new(_options))
            job = await read.Jobs.AsNoTracking().Include(j => j.Stage).SingleAsync(Ct);

        Stage five = job.Stage.ShouldNotBeNull();
        job.StageId = 6;

        await using P6Context write = new(_options);
        await new Repository<Job>(write).UpdateAsync(job, Ct);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);

        await new Repository<Stage>(write).DeleteAsync(five, Ct);

        (await ScalarAsync("select count(*) from Stages where Id = 5")).ShouldBe(0);
        (await ScalarAsync("select count(*) from Jobs where Id = 1")).ShouldBe(1);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    // Control: with the navigation not loaded, the same sequence keeps the job.
    [Fact]
    public async Task Control_DeleteAsync_Of_The_Old_Principal_Keeps_The_Entity_Moved_Off_It_When_The_Navigation_Was_Not_Loaded()
    {
        await SeedJobAsync();

        Job job;
        Stage five;
        await using (P6Context read = new(_options))
        {
            job = await read.Jobs.AsNoTracking().SingleAsync(Ct);
            five = await read.Stages.AsNoTracking().SingleAsync(s => s.Id == 5, Ct);
        }

        job.StageId = 6;

        await using P6Context write = new(_options);
        await new Repository<Job>(write).UpdateAsync(job, Ct);
        await new Repository<Stage>(write).DeleteAsync(five, Ct);

        (await ScalarAsync("select count(*) from Stages where Id = 5")).ShouldBe(0);
        (await ScalarAsync("select StageId from Jobs where Id = 1")).ShouldBe(6);
    }

    // An optional reference cleared through its key, then the old principal updated on the same context.
    [Fact]
    public async Task UpdateAsync_Of_The_Stale_Principal_Should_Not_Restore_An_Optional_Foreign_Key_Cleared_Before_It()
    {
        await using (P6Context seed = new(_options))
        {
            seed.Add(new Stage { Id = 5, Name = "Five" });
            seed.Add(new Note { Id = 1, Text = "N", StageId = 5 });
            await seed.SaveChangesAsync(Ct);
        }

        Note note;
        await using (P6Context read = new(_options))
            note = await read.Notes.AsNoTracking().Include(n => n.Stage).SingleAsync(Ct);

        Stage five = note.Stage.ShouldNotBeNull();
        note.StageId = null;
        five.Name = "Five!";

        await using P6Context write = new(_options);
        await new Repository<Note>(write).UpdateAsync(note, Ct);
        (await ScalarAsync("select StageId from Notes where Id = 1")).ShouldBeNull();

        await new Repository<Stage>(write).UpdateAsync(five, Ct);
        (await ScalarAsync("select StageId from Notes where Id = 1")).ShouldBeNull();
    }

    // Control for the refusal of section 2: a valid update of the department keeps the tracked employee.
    [Fact]
    public async Task Control_A_Valid_Update_Leaves_Tracked_Dependents_With_Pending_Changes_In_The_Context()
    {
        Department department;
        await using (P6Context read = new(_options))
            department = await read.Departments.AsNoTracking().Include(d => d.Company).SingleAsync(d => d.Id == 1, Ct);

        await using P6Context write = new(_options);
        Employee employee = await write.Employees.SingleAsync(e => e.Id == 1, Ct);
        employee.Name = "Renamed";

        department.Name = "D1!";
        await new Repository<Department>(write).UpdateAsync(department, Ct);

        write.Entry(employee).State.ShouldNotBe(EntityState.Detached);
        (await TextAsync("select Name from Employees where Id = 1")).ShouldBe("Renamed");
    }

    [Fact]
    public async Task UpdateAsync_Of_The_Stale_Principal_Should_Not_Revert_A_Foreign_Key_Of_An_Owned_Entity_Saved_Before_It()
    {
        Order order;
        await using (P6Context read = new(_options))
            order = await read.Orders.AsNoTracking().Include(o => o.Address!.Country).SingleAsync(Ct);

        Country jordan = order.Address.ShouldNotBeNull().Country.ShouldNotBeNull();
        jordan.Name = "Jordan!";
        order.Address.CountryId = 8;

        await using P6Context write = new(_options);
        await new Repository<Order>(write).UpdateAsync(order, Ct);
        (await ScalarAsync("select Address_CountryId from Orders where Id = 1")).ShouldBe(8);

        await new Repository<Country>(write).UpdateAsync(jordan, Ct);

        (await TextAsync("select Name from Countries where Id = 7")).ShouldBe("Jordan!");
        (await ScalarAsync("select Address_CountryId from Orders where Id = 1")).ShouldBe(8);
    }

    // ------------------------------------------------------------------------------------------------------
    // 7. A many-to-many whose join entity has a key of its own.
    // ------------------------------------------------------------------------------------------------------

    private async Task SeedArticleAsync()
    {
        await using P6Context seed = new(_options);
        Topic topic = new() { Id = 1, Name = "t" };
        seed.Add(new Article { Id = 1, Title = "A", Topics = [topic] });
        await seed.SaveChangesAsync(Ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UpdateAsync_Should_Not_Duplicate_A_Stored_Link_When_The_Join_Entity_Has_Its_Own_Key(bool topicFirst)
    {
        await SeedArticleAsync();
        (await ScalarAsync("select count(*) from ArticleTopic")).ShouldBe(1);

        Article article;
        await using (P6Context read = new(_options))
            article = await read.Articles.AsNoTracking().Include(a => a.Topics).SingleAsync(Ct);

        Topic topic = article.Topics.Single();
        article.Title = "A!";
        topic.Name = "t!";

        await using P6Context write = new(_options);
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

        (await ScalarAsync("select count(*) from ArticleTopic")).ShouldBe(1);
    }

    // Control: one side only.
    [Fact]
    public async Task Control_UpdateAsync_Keeps_A_Stored_Link_When_Only_One_Side_Is_Updated()
    {
        await SeedArticleAsync();

        Article article;
        await using (P6Context read = new(_options))
            article = await read.Articles.AsNoTracking().Include(a => a.Topics).SingleAsync(Ct);

        article.Title = "A!";

        await using P6Context write = new(_options);
        await new Repository<Article>(write).UpdateAsync(article, Ct);

        (await ScalarAsync("select count(*) from ArticleTopic")).ShouldBe(1);
    }

    // ------------------------------------------------------------------------------------------------------
    // 8. A key set to 0 where the principal with key 0 is hidden by a query filter.
    // ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateAsync_Should_Save_A_Foreign_Key_Changed_To_Zero_When_That_Principal_Is_Hidden_By_A_Query_Filter()
    {
        await using (P6Context seed = new(_options))
        {
            seed.AddRange(new Bin { Id = 0, Name = "hidden", IsHidden = true }, new Bin { Id = 1, Name = "one" });
            seed.Add(new Item { Id = 1, BinId = 1 });
            await seed.SaveChangesAsync(Ct);
        }

        Item item;
        await using (P6Context read = new(_options))
            item = await read.Items.AsNoTracking().Include(i => i.Bin).SingleAsync(Ct);

        item.Bin.ShouldNotBeNull();
        item.BinId = 0;

        await using P6Context write = new(_options);
        await new Repository<Item>(write).UpdateAsync(item, Ct);

        (await ScalarAsync("select BinId from Items where Id = 1")).ShouldBe(0);
    }

    // ------------------------------------------------------------------------------------------------------
    // Model
    // ------------------------------------------------------------------------------------------------------

    public sealed class Writer
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Label
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Post> Posts { get; set; } = [];
    }

    public sealed class Post
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public int WriterId { get; set; }

        public Writer? Writer { get; set; }

        public List<Label> Labels { get; set; } = [];
    }

    public sealed class Company
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Badge
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";
    }

    public sealed class Department
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int CompanyId { get; set; }

        public Company? Company { get; set; }

        public List<Employee> Employees { get; set; } = [];

        public List<Badge> Badges { get; set; } = [];

        public List<Desk> Desks { get; set; } = [];
    }

    public sealed class Desk
    {
        public int Id { get; set; }

        public int DepartmentId { get; set; }

        public Department? Department { get; set; }
    }

    public sealed class Employee
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public int DepartmentId { get; set; }

        public Department? Department { get; set; }
    }

    public sealed class Place
    {
        public string Street { get; set; } = "";
    }

    public sealed class Contact
    {
        public string Phone { get; set; } = "";
    }

    public sealed class Shop
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public Place? Place { get; set; }

        public Contact? Contact { get; set; }
    }

    public sealed class Country
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public sealed class Address
    {
        public string City { get; set; } = "";

        public int CountryId { get; set; }

        public Country? Country { get; set; }
    }

    public sealed class Order
    {
        public int Id { get; set; }

        public string Title { get; set; } = "";

        public Address? Address { get; set; }
    }

    public sealed class Stage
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

    public sealed class Note
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";

        public int? StageId { get; set; }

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

    public sealed class ArticleTopic
    {
        public int Id { get; set; }

        public int ArticleId { get; set; }

        public int TopicId { get; set; }
    }

    public sealed class Bin
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public bool IsHidden { get; set; }
    }

    public sealed class Item
    {
        public int Id { get; set; }

        public int BinId { get; set; }

        public Bin? Bin { get; set; }
    }

    public sealed class P6Context(DbContextOptions<P6Context> options) : DbContext(options)
    {
        public DbSet<Writer> Writers => Set<Writer>();

        public DbSet<Label> Labels => Set<Label>();

        public DbSet<Post> Posts => Set<Post>();

        public DbSet<Company> Companies => Set<Company>();

        public DbSet<Department> Departments => Set<Department>();

        public DbSet<Employee> Employees => Set<Employee>();

        public DbSet<Desk> Desks => Set<Desk>();

        public DbSet<Shop> Shops => Set<Shop>();

        public DbSet<Country> Countries => Set<Country>();

        public DbSet<Order> Orders => Set<Order>();

        public DbSet<Stage> Stages => Set<Stage>();

        public DbSet<Job> Jobs => Set<Job>();

        public DbSet<Article> Articles => Set<Article>();

        public DbSet<Item> Items => Set<Item>();

        public DbSet<Note> Notes => Set<Note>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Writer>().Property(w => w.Id).ValueGeneratedNever();
            modelBuilder.Entity<Label>().Property(l => l.Id).ValueGeneratedNever();
            modelBuilder.Entity<Post>(post =>
            {
                post.Property(p => p.Id).ValueGeneratedNever();
                post.HasOne(p => p.Writer).WithMany().HasForeignKey(p => p.WriterId);
                post.HasMany(p => p.Labels).WithMany(l => l.Posts);
            });
            modelBuilder.Entity<Company>().Property(c => c.Id).ValueGeneratedNever();
            modelBuilder.Entity<Department>(department =>
            {
                department.Property(d => d.Id).ValueGeneratedNever();
                department.HasOne(d => d.Company).WithMany().HasForeignKey(d => d.CompanyId);
                department.OwnsMany(d => d.Badges, badge =>
                {
                    badge.ToTable("DepartmentBadges");
                    badge.WithOwner().HasForeignKey("DepartmentId");
                    badge.HasKey(b => b.Id);
                    badge.Property(b => b.Id).ValueGeneratedNever();
                });
            });
            modelBuilder.Entity<Employee>(employee =>
            {
                employee.Property(e => e.Id).ValueGeneratedNever();
                employee.HasOne(e => e.Department).WithMany(d => d.Employees).HasForeignKey(e => e.DepartmentId);
            });
            modelBuilder.Entity<Desk>(desk =>
            {
                desk.Property(d => d.Id).ValueGeneratedNever();
                desk.HasOne(d => d.Department).WithMany(d => d.Desks).HasForeignKey(d => d.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            });
            modelBuilder.Entity<Shop>(shop =>
            {
                shop.Property(s => s.Id).ValueGeneratedNever();
                shop.OwnsOne(s => s.Place);
                shop.OwnsOne(s => s.Contact, contact => contact.ToTable("ShopContacts"));
            });
            modelBuilder.Entity<Country>().Property(c => c.Id).ValueGeneratedNever();
            modelBuilder.Entity<Order>(order =>
            {
                order.Property(o => o.Id).ValueGeneratedNever();
                order.OwnsOne(o => o.Address, address =>
                    address.HasOne(a => a.Country).WithMany().HasForeignKey(a => a.CountryId));
            });
            modelBuilder.Entity<Note>(note =>
            {
                note.Property(n => n.Id).ValueGeneratedNever();
                note.HasOne(n => n.Stage).WithMany().HasForeignKey(n => n.StageId);
            });
            modelBuilder.Entity<Topic>().Property(t => t.Id).ValueGeneratedNever();
            modelBuilder.Entity<Article>(article =>
            {
                article.Property(a => a.Id).ValueGeneratedNever();
                article.HasMany(a => a.Topics).WithMany(t => t.Articles).UsingEntity<ArticleTopic>(
                    right => right.HasOne<Topic>().WithMany().HasForeignKey(at => at.TopicId),
                    left => left.HasOne<Article>().WithMany().HasForeignKey(at => at.ArticleId),
                    join => join.HasKey(at => at.Id));
            });
            modelBuilder.Entity<Bin>(bin =>
            {
                bin.Property(b => b.Id).ValueGeneratedNever();
                bin.HasQueryFilter(b => !b.IsHidden);
            });
            modelBuilder.Entity<Item>(item =>
            {
                item.Property(i => i.Id).ValueGeneratedNever();
                item.HasOne(i => i.Bin).WithMany().HasForeignKey(i => i.BinId);
            });
            modelBuilder.Entity<Job>(job =>
            {
                job.Property(j => j.Id).ValueGeneratedNever();
                job.HasOne(j => j.Stage).WithMany().HasForeignKey(j => j.StageId);
            });
        }
    }
}
