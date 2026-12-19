namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class QuerySpecificationTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly ShopContext _db;

    public QuerySpecificationTests()
    {
        _db = _database.CreateContext();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private sealed class ActiveCustomers : QuerySpecification<Customer>
    {
        public ActiveCustomers(string? search = null, int page = 1, int pageSize = 10)
        {
            Query.Where(c => c.IsActive);
            SearchFor(search, c => c.Name, c => c.Email);
            OrderBy(c => c.Name);
            Page(page, pageSize);
        }
    }

    private sealed class CustomerNames : QuerySpecification<Customer, string>
    {
        public CustomerNames()
        {
            Where(c => c.Age >= 18);
            OrderBy(c => c.Name);
            Select(c => c.Name);
        }
    }

    private sealed class ActiveSpecification : Specification<Customer>
    {
        public override System.Linq.Expressions.Expression<Func<Customer, bool>> ToExpression() => c => c.IsActive;
    }

    private sealed class MinorSpecification : Specification<Customer>
    {
        public override System.Linq.Expressions.Expression<Func<Customer, bool>> ToExpression() => c => c.Age < 18;
    }

    [Fact]
    public async Task WithSpecification_Should_Filter_Order_And_Page()
    {
        var query = Spec.Query<Customer>().Where(c => c.IsActive).OrderBy(c => c.Name).Page(1, 2);

        var names = await _db.Customers.WithSpecification(query).Select(c => c.Name).ToListAsync(Ct);

        names.ShouldBe(["100% Dave", "Alice"]);
    }

    [Fact]
    public async Task A_Derived_Specification_Should_Describe_The_Query_In_Its_Constructor()
    {
        var names = (await _db.Customers.ToListAsync(new ActiveCustomers(page: 2, pageSize: 2), Ct)).Select(c => c.Name);

        names.ShouldBe(["Bob", "Eve"]);
    }

    [Fact]
    public async Task Where_Should_Translate_Composed_Specifications()
    {
        var adultsOnly = new ActiveSpecification() & !new MinorSpecification();
        var query = Spec.Query<Customer>().Where(adultsOnly).OrderBy(c => c.Id);

        var names = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name);

        names.ShouldBe(["Alice", "100% Dave", "Eve"]);
    }

    [Fact]
    public async Task Where_With_A_False_Condition_Should_Add_Nothing()
    {
        string? tier = null;
        var query = Spec.Query<Customer>()
            .Where(c => c.IsActive)
            .Where(c => c.Tier == Tier.Gold, condition: tier is not null);

        (await _db.Customers.CountAsync(query, Ct)).ShouldBe(4);
    }

    [Fact]
    public async Task Search_Should_Become_A_Parameterised_Like_With_An_Escape_Character()
    {
        var query = Spec.Query<Customer>().Search(c => c.Email, "%@example.com").OrderBy(c => c.Id);

        string sql = _db.Customers.WithSpecification(query).ToQueryString();
        var names = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name);

        sql.ShouldContain("LIKE");
        sql.ShouldContain("ESCAPE");
        sql.ShouldMatch("LIKE @", "the pattern should be sent as a parameter, not inlined");
        names.ShouldBe(["Alice", "Bob", "100% Dave"]);
    }

    [Fact]
    public async Task Searches_In_One_Group_Should_Be_Alternatives_And_Groups_Should_All_Match()
    {
        var query = Spec.Query<Customer>()
            .Search(c => c.Name, "A%", group: 1)
            .Search(c => c.Email, "%sample.org", group: 1)
            .Search(c => c.Name, "%e", group: 2)
            .OrderBy(c => c.Id);

        var names = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name);

        names.ShouldBe(["Alice", "Eve"]);
    }

    [Theory]
    [InlineData("100%", "100% Dave")]
    [InlineData("_x", "100% Dave")]
    [InlineData("SAMPLE", "Eve")]
    public async Task SearchFor_Should_Match_User_Text_Literally(string term, string expected)
    {
        var query = Spec.Query<Customer>().SearchFor(term, c => c.Name, c => c.Email);

        var names = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name);

        names.ShouldBe([expected]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SearchFor_With_A_Blank_Term_Should_Add_Nothing(string? term)
    {
        var query = Spec.Query<Customer>().SearchFor(term, c => c.Name, c => c.Email);

        (await _db.Customers.CountAsync(query, Ct)).ShouldBe(5);
    }

    [Fact]
    public async Task Search_Should_Agree_With_In_Memory_Evaluation()
    {
        var query = Spec.Query<Customer>()
            .Search(c => c.Email, "%\\_x@%")
            .Search(c => c.Name, "_ob")
            .OrderBy(c => c.Id);

        var fromDatabase = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name).ToList();
        var inMemory = query.Evaluate(await _db.Customers.ToListAsync(Ct)).Select(c => c.Name);

        fromDatabase.ShouldBe(["Bob", "100% Dave"]);
        inMemory.ShouldBe(fromDatabase);
    }

    [Fact]
    public async Task Include_And_ThenInclude_Should_Load_The_Graph()
    {
        var query = Spec.Query<Customer>()
            .Include(c => c.Orders).ThenInclude(o => o.Items)
            .Where(c => c.Name == "Alice")
            .AsNoTracking();

        Customer alice = (await _db.Customers.ToListAsync(query, Ct)).Single();

        alice.Orders.Count.ShouldBe(2);
        alice.Orders.SelectMany(o => o.Items).Select(i => i.Sku).Order().ShouldBe(["SKU-1", "SKU-2", "SKU-3"]);
        query.Includes.Single().Path.ShouldBe("Orders.Items");
    }

    [Fact]
    public async Task ThenInclude_Should_Continue_From_A_Reference_Navigation()
    {
        var query = Spec.Query<Order>()
            .Include(o => o.Customer).ThenInclude(c => c!.Orders)
            .Where(o => o.Total > 200)
            .AsNoTrackingWithIdentityResolution();

        Order order = (await _db.Orders.ToListAsync(query, Ct)).Single();

        order.Customer.ShouldNotBeNull().Name.ShouldBe("100% Dave");
        order.Customer.Orders.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Include_Should_Accept_A_String_Path()
    {
        var query = Spec.Query<Customer>().Include("Orders.Items").Where(c => c.Name == "Bob").AsNoTracking();

        Customer bob = (await _db.Customers.ToListAsync(query, Ct)).Single();

        bob.Orders.Single().Items.Single().Sku.ShouldBe("SKU-1");
    }

    [Fact]
    public async Task Include_Should_Support_A_Filtered_Collection()
    {
        var query = Spec.Query<Customer>()
            .Include(c => c.Orders.Where(o => o.Total > 100)).ThenInclude(o => o.Items)
            .Where(c => c.Name == "Alice")
            .AsNoTracking();

        Customer alice = (await _db.Customers.ToListAsync(query, Ct)).Single();

        alice.Orders.Single().Total.ShouldBe(120.5);
        alice.Orders.Single().Items.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Include_With_A_False_Condition_Should_Drop_Its_ThenIncludes_Too()
    {
        var query = Spec.Query<Customer>()
            .Include(c => c.Orders, condition: false).ThenInclude(o => o.Items)
            .Where(c => c.Name == "Alice")
            .AsNoTracking();

        Customer alice = (await _db.Customers.ToListAsync(query, Ct)).Single();

        query.Includes.ShouldBeEmpty();
        alice.Orders.ShouldBeEmpty();
    }

    [Fact]
    public async Task Tracking_Options_Should_Reach_The_Change_Tracker()
    {
        await _db.Customers.ToListAsync(Spec.Query<Customer>().AsNoTracking(), Ct);
        _db.ChangeTracker.Entries().ShouldBeEmpty();

        await _db.Customers.ToListAsync(Spec.Query<Customer>().AsNoTracking().AsTracking(), Ct);
        _db.ChangeTracker.Entries().Count().ShouldBe(5);
    }

    [Fact]
    public async Task AsSplitQuery_Should_Load_Collections_With_Separate_Queries()
    {
        var query = Spec.Query<Customer>().Include(c => c.Orders).AsSplitQuery().AsNoTracking().OrderBy(c => c.Id);

        string sql = _db.Customers.WithSpecification(query).ToQueryString();
        var customers = await _db.Customers.ToListAsync(query, Ct);

        sql.ShouldContain("split-query");
        customers.Sum(c => c.Orders.Count).ShouldBe(4);
    }

    [Fact]
    public void TagWith_Should_Write_Every_Tag_Into_The_Command()
    {
        var query = Spec.Query<Customer>().TagWith("customer list").TagWith("skipped", condition: false).TagWith("page 1");

        string sql = _db.Customers.WithSpecification(query).ToQueryString();

        sql.ShouldContain("-- customer list");
        sql.ShouldContain("-- page 1");
        sql.ShouldNotContain("skipped");
    }

    [Fact]
    public async Task IgnoreQueryFilters_Should_Apply_To_The_Results_And_To_The_Count()
    {
        var everyone = Spec.Query<Customer>().IgnoreQueryFilters();

        (await _db.Customers.ToListAsync(everyone, Ct)).Count.ShouldBe(6);
        (await _db.Customers.CountAsync(everyone, Ct)).ShouldBe(6);
        (await _db.Customers.CountAsync(Spec.Query<Customer>(), Ct)).ShouldBe(5);
    }

    [Fact]
    public async Task SeekAfter_Should_Continue_After_The_Last_Key()
    {
        var firstPage = Spec.Query<Customer>().OrderBy(c => c.Id).Take(2);
        var first = await _db.Customers.ToListAsync(firstPage, Ct);

        var nextPage = Spec.Query<Customer>().OrderBy(c => c.Id).Take(2).SeekAfter(first[^1].Id);
        var next = await _db.Customers.ToListAsync(nextPage, Ct);

        first.Select(c => c.Id).ShouldBe([1, 2]);
        next.Select(c => c.Id).ShouldBe([3, 4]);
        (await _db.Customers.CountAsync(nextPage, Ct)).ShouldBe(5, "a keyset position is not part of the criteria");
    }

    [Fact]
    public async Task SeekAfter_Should_Work_On_A_Descending_Text_Key()
    {
        var query = Spec.Query<Customer>().OrderByDescending(c => c.Name).Take(2).SeekAfter("Carol");

        var names = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name);

        names.ShouldBe(["Bob", "Alice"]);
    }

    [Fact]
    public async Task OrderBy_Should_Accept_Member_Names_As_Text()
    {
        var query = Spec.Query<Customer>().OrderBy("tier desc, age", "Tier", "Age", "Name");

        var names = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name);

        names.ShouldBe(["Eve", "Alice", "Carol", "Bob", "100% Dave"]);
    }

    [Fact]
    public async Task Select_Should_Project_In_The_Database()
    {
        string sql = _db.Customers.WithSpecification(new CustomerNames()).ToQueryString();
        var names = await _db.Customers.ToListAsync(new CustomerNames(), Ct);

        names.ShouldBe(["100% Dave", "Alice", "Carol", "Eve"]);
        sql.ShouldNotContain("Email");
    }

    [Fact]
    public async Task SelectMany_Should_Page_The_Flattened_Results()
    {
        var query = Spec.Query<Customer>().Take(2).SelectMany(c => c.Orders);

        var orders = await _db.Customers.ToListAsync(query, Ct);
        var page = await _db.Customers.ToPagedResultAsync(query, Ct);

        // Two orders, not the three orders of the first two customers.
        orders.Count.ShouldBe(2);
        page.TotalCount.ShouldBe(4);
    }

    [Fact]
    public async Task ToPagedResultAsync_Should_Return_The_Page_And_The_Total()
    {
        var page = await _db.Customers.ToPagedResultAsync(new ActiveCustomers(page: 2, pageSize: 2), Ct);

        page.Items.Select(c => c.Name).ShouldBe(["Bob", "Eve"]);
        page.TotalCount.ShouldBe(4);
        page.PageNumber.ShouldBe(2);
        page.TotalPages.ShouldBe(2);
        page.HasPreviousPage.ShouldBeTrue();
        page.HasNextPage.ShouldBeFalse();
    }

    [Fact]
    public async Task PostProcess_Should_Run_After_The_Query()
    {
        var query = Spec.Query<Customer>()
            .OrderBy(c => c.Id)
            .PostProcess(customers => customers.Where(c => c.Name.Length == 3));

        var names = (await _db.Customers.ToListAsync(query, Ct)).Select(c => c.Name);

        names.ShouldBe(["Bob", "Eve"]);
    }

    [Fact]
    public async Task A_Custom_Step_Should_Read_What_A_Custom_Builder_Method_Stored()
    {
        var evaluator = SpecificationEvaluator.Default.With(new GoldOnlyStep());
        var query = Spec.Query<Customer>().OrderBy(c => c.Id);
        query.Items[GoldOnlyStep.Key] = true;

        var names = (await _db.Customers.ToListAsync(query, Ct, evaluator)).Select(c => c.Name);

        names.ShouldBe(["Alice", "Carol", "Eve"]);
        (await _db.Customers.CountAsync(query, Ct, evaluator)).ShouldBe(3);
        (await _db.Customers.CountAsync(query, Ct)).ShouldBe(5, "the default evaluator does not know the custom step");
    }

    [Fact]
    public async Task ExecuteDeleteAsync_Should_Delete_Matching_Rows_Without_Loading_Them()
    {
        var inactive = Spec.Query<Customer>().Where(c => !c.IsActive).OrderBy(c => c.Name).Take(1);

        int deleted = await _db.Customers.ExecuteDeleteAsync(inactive, Ct);

        deleted.ShouldBe(1);
        _db.ChangeTracker.Entries().ShouldBeEmpty();
        (await _db.Customers.CountAsync(Ct)).ShouldBe(4);
    }

    [Fact]
    public void A_Projected_Specification_Without_A_Projection_Should_Say_So()
    {
        var exception = Should.Throw<InvalidOperationException>(
            () => _db.Customers.WithSpecification(new UnfinishedProjection()));

        exception.Message.ShouldContain("Select");
    }

    private sealed class UnfinishedProjection : QuerySpecification<Customer, string>;

    private sealed class GoldOnlyStep : IQueryEvaluationStep
    {
        public const string Key = "GoldOnly";

        public QueryEvaluationPhase Phase => QueryEvaluationPhase.Criteria;

        public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) =>
            specification.Items.ContainsKey(Key) && source is IQueryable<Customer> customers
                ? (IQueryable<T>)customers.Where(c => c.Tier == Tier.Gold)
                : source;
    }
}
