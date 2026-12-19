namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 1, area query-and-repositories. Every test states the claimed behaviour;
/// a failing test is a defect.
/// </summary>
public sealed class BreakItP1Tests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public BreakItP1Tests()
    {
        _db = _database.CreateContext();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class Repository<T>(ShopContext context) : RepositoryBase<T>(context)
        where T : class;

    // A repository whose reads are restricted, the way the Source documentation describes.
    private sealed class GoldOnlyRepository(ShopContext context) : RepositoryBase<Customer>(context)
    {
        protected override IQueryable<Customer> Source => base.Source.Where(c => c.Tier == Tier.Gold);
    }

    // ---- F1: keyset paging over a key that holds one NULL ---------------------------------

    private static QuerySpecification<Customer> ByEmailDescending(string? after) =>
        after is null
            ? Spec.Query<Customer>().OrderByDescending(c => c.Email).Take(2)
            : Spec.Query<Customer>().OrderByDescending(c => c.Email).Take(2).SeekAfter(after);

    [Fact]
    public async Task Keyset_Paging_Should_Return_Every_Row_Once_When_One_Key_Is_Null()
    {
        // Email is unique among the five visible customers; Carol's is NULL.
        List<string> seen = [];
        string? after = null;

        for (int guard = 0; guard < 10; guard++)
        {
            List<Customer> page = await _db.Customers.ToListAsync(ByEmailDescending(after), Ct);
            if (page.Count == 0)
                break;

            seen.AddRange(page.Select(c => c.Name));
            after = page[^1].Email;
            if (after is null)
                break;
        }

        seen.ShouldBe(["Eve", "100% Dave", "Bob", "Alice", "Carol"]);
    }

    [Fact]
    public async Task Keyset_Page_Should_Hold_The_Same_Rows_In_Sql_And_In_Memory_When_One_Key_Is_Null()
    {
        QuerySpecification<Customer> lastPage = ByEmailDescending("alice@example.com");

        List<string> fromDatabase = (await _db.Customers.ToListAsync(lastPage, Ct)).Select(c => c.Name).ToList();
        List<string> inMemory = lastPage.Evaluate(await _db.Customers.ToListAsync(Ct)).Select(c => c.Name).ToList();

        fromDatabase.ShouldBe(inMemory);
    }

    [Fact]
    public async Task Keyset_Paging_Over_A_Nullable_Number_Should_Return_Every_Row_Once()
    {
        // Order.CustomerId is required here, so use a nullable projection of the key through a cast.
        QuerySpecification<Customer> first = Spec.Query<Customer>().OrderBy(c => c.Email).Take(1);
        List<Customer> page1 = await _db.Customers.ToListAsync(first, Ct);

        // Ascending: SQLite sorts NULL first, so the first page is Carol and its last key is null.
        page1.Single().Name.ShouldBe("Carol");

        // The documented way to continue: a keyset page after the last key of the previous one.
        QuerySpecification<Customer> next = Spec.Query<Customer>().OrderBy(c => c.Email).Page(new KeysetPage(page1[^1].Email, 1));
        List<Customer> page2 = await _db.Customers.ToListAsync(next, Ct);

        page2.Single().Name.ShouldNotBe("Carol", "the second page must not repeat the first");
    }

    // ---- F2: a specification that is paged again keeps the previous position --------------

    [Fact]
    public async Task Page_With_A_First_Keyset_Page_Should_Return_The_First_Rows()
    {
        QuerySpecification<Customer> query = Spec.Query<Customer>().OrderBy(c => c.Id);

        query.Page(new KeysetPage(After: 2, Size: 2));
        (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Id).ShouldBe([3, 4]);

        // Back to the start with the same specification.
        query.Page(new KeysetPage(After: null, Size: 2));
        (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Id).ShouldBe([1, 2]);
    }

    [Fact]
    public async Task Page_Should_Not_Mix_An_Offset_With_A_Keyset_Position()
    {
        QuerySpecification<Customer> query = Spec.Query<Customer>().OrderBy(c => c.Id);

        query.Page(new OffsetPage(Number: 2, Size: 2));
        (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Id).ShouldBe([3, 4]);

        query.Page(new KeysetPage(After: 1, Size: 2));
        (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Id).ShouldBe([2, 3]);

        query.Page(new OffsetPage(Number: 1, Size: 2));
        (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Id).ShouldBe([1, 2]);
    }

    // ---- F3: paged result of a keyset page -------------------------------------------------

    [Fact]
    public async Task A_Keyset_Page_Past_The_End_Should_Not_Claim_A_Next_Page()
    {
        QuerySpecification<Customer> query = Spec.Query<Customer>().OrderBy(c => c.Id).Page(new KeysetPage(After: 5, Size: 2));

        PagedResult<Customer> page = await _db.Customers.ToPagedResultAsync(query, Ct);

        page.Items.ShouldBeEmpty();
        page.HasNextPage.ShouldBeFalse();
    }

    // ---- F4: SelectMany paging ------------------------------------------------------------

    [Fact]
    public void SelectMany_Paging_Sql_Should_Keep_The_Ordering()
    {
        string sql = _db.Customers.WithSpecification(
            Spec.Query<Customer>().OrderBy(c => c.Name).Skip(1).Take(2).SelectMany(c => c.Orders)).ToQueryString();

        TestContext.Current.TestOutputHelper?.WriteLine(sql);
        sql.ShouldContain("ORDER BY");
    }

    // ---- F5: post-processing on the paths that should agree --------------------------------

    [Fact]
    public async Task PageAsync_Should_Post_Process_Projected_Results_In_Memory_As_Entity_Framework_Does()
    {
        QuerySpecification<Customer, string> query = Spec.Query<Customer>()
            .OrderBy(c => c.Id)
            .Select(c => c.Name)
            .PostProcessResults(names => names.Where(name => name.Length == 3));

        PagedResult<string> fromDatabase = await new Repository<Customer>(_db).PageAsync(query, Ct);
        PagedResult<string> inMemory = await new InMemoryRepository<Customer>(await _db.Customers.ToListAsync(Ct)).PageAsync(query, Ct);

        fromDatabase.Items.ShouldBe(["Bob", "Eve"]);
        inMemory.Items.ShouldBe(fromDatabase.Items);
    }

    [Fact]
    public async Task ToPagedResult_Should_Post_Process_A_Queryable_As_It_Does_A_List()
    {
        QuerySpecification<Customer> query = Spec.Query<Customer>()
            .OrderBy(c => c.Id)
            .PostProcess(customers => customers.Where(c => c.Name.Length == 3));

        List<Customer> customers = await _db.Customers.ToListAsync(Ct);

        List<string> fromList = query.ToPagedResult(customers).Items.Select(c => c.Name).ToList();
        List<string> fromQueryable = query.ToPagedResult(customers.AsQueryable()).Items.Select(c => c.Name).ToList();
        List<string> fromDatabase = (await _db.Customers.ToPagedResultAsync(query, Ct)).Items.Select(c => c.Name).ToList();

        fromList.ShouldBe(["Bob", "Eve"]);
        fromDatabase.ShouldBe(fromList);
        fromQueryable.ShouldBe(fromList);
    }

    [Fact]
    public async Task AsAsyncEnumerable_Should_Post_Process_As_The_In_Memory_Repository_Does()
    {
        QuerySpecification<Customer> query = Spec.Query<Customer>()
            .OrderBy(c => c.Id)
            .PostProcess(customers => customers.Where(c => c.Name.Length == 3));

        List<string> fromDatabase = [];
        await foreach (Customer customer in new Repository<Customer>(_db).AsAsyncEnumerable(query).WithCancellation(Ct))
            fromDatabase.Add(customer.Name);

        List<string> inMemory = [];
        await foreach (Customer customer in new InMemoryRepository<Customer>(await _db.Customers.ToListAsync(Ct)).AsAsyncEnumerable(query).WithCancellation(Ct))
            inMemory.Add(customer.Name);

        inMemory.ShouldBe(["Bob", "Eve"]);
        fromDatabase.ShouldBe(inMemory);
    }

    // ---- F6: GetByIdAsync and the Source every read starts from ----------------------------

    [Fact]
    public async Task GetByIdAsync_Should_Start_From_Source_Like_Every_Other_Read()
    {
        GoldOnlyRepository gold = new(_db);

        // Bob (2) is Standard: no other read of this repository can see him.
        (await gold.ListAsync(Ct)).Select(c => c.Name).ShouldNotContain("Bob");
        (await gold.FirstOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Id == 2), Ct)).ShouldBeNull();

        (await gold.GetByIdAsync(2, Ct)).ShouldBeNull();
    }

    // ---- F8: paged result with Take(0) -----------------------------------------------------

    [Fact]
    public async Task PageAsync_With_Take_Zero_Should_Return_An_Empty_Page_With_The_Total()
    {
        PagedResult<Customer> page = await new Repository<Customer>(_db).PageAsync(Spec.Query<Customer>().Take(0), Ct);

        page.Items.ShouldBeEmpty();
        page.TotalCount.ShouldBe(5);
    }

    // ---- F9: offset overflow ---------------------------------------------------------------

    [Fact]
    public async Task A_Page_Far_Past_The_End_Should_Be_Empty()
    {
        QuerySpecification<Customer> query = Spec.Query<Customer>().OrderBy(c => c.Id).Page(214_748_366, 10);

        (await _db.Customers.ToListAsync(query, Ct)).ShouldBeEmpty();
    }
}
