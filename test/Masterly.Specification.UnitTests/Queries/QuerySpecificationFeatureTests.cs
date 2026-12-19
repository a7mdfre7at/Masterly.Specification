using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class QuerySpecificationFeatureTests
{
    private record Tag(string Label);

    private record Address(string City);

    private record Product(int Id, string Name, string? Description, decimal Price, int Stock, Address Address, List<Tag> Tags);

    private static readonly List<Product> Products =
    [
        new(1, "Laptop", "A fast 15% lighter machine", 1200m, 5, new("Amman"), [new("tech"), new("work")]),
        new(2, "Mouse", "Wireless", 25m, 0, new("Irbid"), [new("tech")]),
        new(3, "Desk", null, 300m, 2, new("Amman"), []),
        new(4, "Lamp", "Warm_light desk lamp", 40m, 12, new("Zarqa"), [new("home")]),
        new(5, "Monitor", "4K panel", 450m, 3, new("Irbid"), [new("tech"), new("work"), new("home")]),
        new(6, "Chair", "Ergonomic", 220m, 0, new("Amman"), [new("work")])
    ];

    private sealed class InStock : Specification<Product>
    {
        public override Expression<Func<Product, bool>> ToExpression() => p => p.Stock > 0;
    }

    private sealed class AffordableInStock : QuerySpecification<Product>
    {
        public AffordableInStock(decimal? maxPrice, string? search)
        {
            Query.Where(new InStock())
                .Where(p => p.Price <= maxPrice, condition: maxPrice.HasValue);

            SearchFor(search, p => p.Name, p => p.Description);
            OrderBy(p => p.Price);
        }
    }

    private sealed class NamesOfInStock : QuerySpecification<Product, string>
    {
        public NamesOfInStock()
        {
            Where(new InStock());
            OrderBy(p => p.Name);
            Select(p => p.Name);
        }
    }

    private static IEnumerable<int> Ids(IEnumerable<Product> products) => products.Select(p => p.Id);

    [Fact]
    public void A_Derived_Specification_Should_Describe_The_Query_In_Its_Constructor()
    {
        Ids(new AffordableInStock(null, null).Evaluate(Products)).ShouldBe([4, 3, 5, 1]);
        Ids(new AffordableInStock(400m, null).Evaluate(Products)).ShouldBe([4, 3]);
        Ids(new AffordableInStock(null, "desk").Evaluate(Products)).ShouldBe([4, 3]);
    }

    [Fact]
    public void Conditional_Methods_Should_Do_Nothing_When_The_Condition_Is_False()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .Where(new InStock(), condition: false)
            .Where((ISpecification<Product>)new InStock(), condition: false)
            .Search(p => p.Name, "L%", condition: false)
            .Skip(3, condition: false)
            .Take(1, condition: false)
            .Include("Tags", condition: false)
            .TagWith("ignored", condition: false)
            .WithCacheKey("ignored", condition: false)
            .AsNoTracking(condition: false)
            .AsSplitQuery(condition: false)
            .IgnoreQueryFilters(condition: false)
            .IgnoreAutoIncludes(condition: false);

        query.Evaluate(Products).Count().ShouldBe(6);
        query.Searches.ShouldBeEmpty();
        query.Includes.ShouldBeEmpty();
        query.Tags.ShouldBeEmpty();
        query.CacheEnabled.ShouldBeFalse();
        query.Tracking.ShouldBe(QueryTracking.Default);
        query.IsSplitQuery.ShouldBeFalse();
        query.IgnoresQueryFilters.ShouldBeFalse();
        query.IgnoresAutoIncludes.ShouldBeFalse();
        query.Describe().ShouldBe("ALL");
    }

    [Fact]
    public void Search_Should_Or_Within_A_Group_And_And_Across_Groups()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .Search(p => p.Name, "L%", group: 1)
            .Search(p => p.Name, "M%", group: 1)
            .Search(p => p.Description, "%a%", group: 2);

        Ids(query.Evaluate(Products)).ShouldBe([1, 4, 5]);
        Ids(query.Apply(Products.AsQueryable())).ShouldBe([1, 4, 5]);
        query.IsSatisfiedBy(Products[1]).ShouldBeFalse();
        query.Searches.Count.ShouldBe(3);
    }

    [Fact]
    public void Search_Should_Not_Match_A_Null_Member()
    {
        Ids(Spec.Query<Product>().Search(p => p.Description, "%").Evaluate(Products)).ShouldBe([1, 2, 4, 5, 6]);
    }

    [Theory]
    [InlineData("15%", new[] { 1 })]
    [InlineData("m_light", new[] { 4 })]
    [InlineData("LAMP", new[] { 4 })]
    [InlineData("  desk  ", new[] { 3, 4 })]
    [InlineData(null, new[] { 1, 2, 3, 4, 5, 6 })]
    [InlineData("  ", new[] { 1, 2, 3, 4, 5, 6 })]
    public void SearchFor_Should_Match_User_Text_Literally_In_Any_Field(string? term, int[] expected)
    {
        QuerySpecification<Product> query = Spec.Query<Product>().SearchFor(term, p => p.Name, p => p.Description);

        Ids(query.Evaluate(Products)).ShouldBe(expected);
    }

    [Fact]
    public void Several_SearchFor_Calls_Should_All_Have_To_Match()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .SearchFor("a", p => p.Name)
            .SearchFor("desk", p => p.Name, p => p.Description);

        Ids(query.Evaluate(Products)).ShouldBe([4]);
        Should.Throw<ArgumentException>(() => Spec.Query<Product>().SearchFor("x"));
    }

    [Fact]
    public void ToSpecification_Should_Combine_The_Filter_And_The_Searches()
    {
        ISpecification<Product> specification = Spec.Query<Product>()
            .Where(new InStock())
            .Search(p => p.Name, "%a%")
            .Take(1)
            .ToSpecification();

        Ids(Products.Where(specification.IsSatisfiedBy)).ShouldBe([1, 4]);
        Ids(Products.AsQueryable().Where(specification.ToExpression())).ShouldBe([1, 4]);
        Spec.Query<Product>().ToSpecification().IsSatisfiedBy(Products[0]).ShouldBeTrue();
    }

    [Fact]
    public void A_Skipped_OrderBy_Should_Keep_The_Earlier_Ordering_And_Drop_Its_ThenBy_Calls()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .OrderBy(p => p.Address.City)
            .ThenByDescending(p => p.Price)
            .OrderBy(p => p.Name, condition: false)
            .ThenBy(p => p.Id);

        query.Orderings.Count.ShouldBe(2);
        Ids(query.Evaluate(Products)).ShouldBe([1, 3, 6, 5, 2, 4]);
    }

    [Fact]
    public void ThenBy_With_A_False_Condition_Should_Be_Skipped()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .OrderBy(p => p.Address.City)
            .ThenBy(p => p.Price, condition: false)
            .ThenBy(p => p.Name);

        Ids(query.Evaluate(Products)).ShouldBe([6, 3, 1, 5, 2, 4]);
    }

    [Theory]
    [InlineData("price", new[] { 2, 4, 6, 3, 5, 1 })]
    [InlineData("Price DESC", new[] { 1, 5, 3, 6, 4, 2 })]
    [InlineData("address.city, price descending", new[] { 1, 3, 6, 5, 2, 4 })]
    [InlineData(" Stock asc ,  Name ", new[] { 6, 2, 3, 5, 1, 4 })]
    public void OrderBy_Should_Accept_Member_Names_As_Text(string ordering, int[] expected)
    {
        QuerySpecification<Product> query = Spec.Query<Product>().OrderBy(p => p.Id).OrderBy(ordering);

        Ids(query.Evaluate(Products)).ShouldBe(expected);
        Ids(query.Apply(Products.AsQueryable())).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Missing")]
    [InlineData("Price sideways")]
    [InlineData("Price desc extra")]
    [InlineData(" , ")]
    [InlineData("Address.Planet")]
    public void OrderBy_Should_Reject_Text_It_Cannot_Use(string ordering)
    {
        Should.Throw<ArgumentException>(() => Spec.Query<Product>().OrderBy(ordering));
    }

    [Fact]
    public void OrderBy_Should_Enforce_The_Allowed_Fields()
    {
        Spec.Query<Product>().OrderBy("name desc, PRICE", "Name", "Price").Orderings.Count.ShouldBe(2);

        ArgumentException exception = Should.Throw<ArgumentException>(
            () => Spec.Query<Product>().OrderBy("Name, Stock", "Name", "Price"));

        exception.Message.ShouldContain("Stock");
    }

    [Fact]
    public void SeekAfter_Should_Continue_After_The_Last_Key()
    {
        QuerySpecification<Product> ascending = Spec.Query<Product>().OrderBy(p => p.Id).Take(2).SeekAfter(2);
        QuerySpecification<Product> descending = Spec.Query<Product>().OrderByDescending(p => p.Price).Take(2).SeekAfter(300m);
        QuerySpecification<Product> byName = Spec.Query<Product>().OrderBy(p => p.Name).SeekAfter("Lamp");

        Ids(ascending.Evaluate(Products)).ShouldBe([3, 4]);
        Ids(ascending.Apply(Products.AsQueryable())).ShouldBe([3, 4]);
        Ids(descending.Evaluate(Products)).ShouldBe([6, 4]);
        Ids(byName.Apply(Products.AsQueryable())).ShouldBe([1, 5, 2]);
        ascending.SeekPredicate.ShouldNotBeNull();
        ascending.ApplyCriteria(Products.AsQueryable()).Count().ShouldBe(6);
    }

    [Fact]
    public void SeekAfter_Should_Convert_The_Key_And_Explain_Misuse()
    {
        Ids(Spec.Query<Product>().OrderBy(p => p.Price).SeekAfter(300).Evaluate(Products)).ShouldBe([5, 1]);

        Should.Throw<InvalidOperationException>(() => Spec.Query<Product>().SeekAfter(1));
        Should.Throw<InvalidOperationException>(() => Spec.Query<Product>().OrderBy(p => p.Id).ThenBy(p => p.Name).SeekAfter(1));
        Should.Throw<ArgumentException>(() => Spec.Query<Product>().OrderBy(p => p.Id).SeekAfter("not a number"));
    }

    [Fact]
    public void Changing_The_Ordering_Should_Discard_The_Keyset_Position()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().OrderBy(p => p.Id).SeekAfter(4);

        query.OrderBy(p => p.Name).SeekPredicate.ShouldBeNull();
        query.Evaluate(Products).Count().ShouldBe(6);
    }

    [Fact]
    public void Include_Should_Record_Navigation_Paths()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .Include(p => p.Address)
            .Include(p => p.Tags.Where(t => t.Label != "home")).ThenInclude(t => t.Label)
            .Include("Address.City")
            .Where(new InStock());

        query.Includes.Select(i => i.Path).ShouldBe(["Address", "Tags.Label", "Address.City"]);
        query.Includes[1].ShouldBeOfType<ExpressionInclude>().Steps.Count.ShouldBe(2);
        query.Includes[2].ShouldBeOfType<StringInclude>();
        Ids(query.Evaluate(Products)).ShouldBe([1, 3, 4, 5]);
    }

    [Fact]
    public void An_Include_Is_One_Of_Two_Closed_Cases()
    {
        static string Kind(IncludeDescriptor include) => include switch
        {
            ExpressionInclude expression => $"expression with {expression.Steps.Count} step(s)",
            StringInclude path => $"path {path.Path}"
        };

        QuerySpecification<Product> query = Spec.Query<Product>().Include(p => p.Tags).Include("Address");

        query.Includes.Select(Kind).ShouldBe(["expression with 1 step(s)", "path Address"]);
    }

    [Fact]
    public void Provider_Options_Should_Be_Recorded()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .AsNoTrackingWithIdentityResolution()
            .AsSplitQuery()
            .IgnoreQueryFilters()
            .IgnoreAutoIncludes()
            .TagWith("first")
            .TagWith("second");

        query.Tracking.ShouldBe(QueryTracking.NoTrackingWithIdentityResolution);
        query.AsTracking().Tracking.ShouldBe(QueryTracking.Tracking);
        query.AsNoTracking().Tracking.ShouldBe(QueryTracking.NoTracking);
        query.IsSplitQuery.ShouldBeTrue();
        query.IgnoresQueryFilters.ShouldBeTrue();
        query.IgnoresAutoIncludes.ShouldBeTrue();
        query.Tags.ShouldBe(["first", "second"]);
    }

    [Fact]
    public void Caching_Should_Record_A_Key_And_A_Duration()
    {
        Spec.Query<Product>().CacheEnabled.ShouldBeFalse();
        Spec.Query<Product>().WithCacheKey("products").CacheKey.ShouldBe("products");
        Spec.Query<Product>().EnableCache("ProductsByCity").CacheKey.ShouldBe("ProductsByCity");

        QuerySpecification<Product> query = Spec.Query<Product>().EnableCache("ProductsByCity", "Amman", 2, null).CacheFor(TimeSpan.FromMinutes(5));

        query.CacheKey.ShouldBe("ProductsByCity-Amman-2-");
        query.CacheEnabled.ShouldBeTrue();
        query.CacheDuration.ShouldBe(TimeSpan.FromMinutes(5));
        Should.Throw<ArgumentOutOfRangeException>(() => query.CacheFor(TimeSpan.Zero));
    }

    [Fact]
    public void Items_Should_Carry_Custom_State()
    {
        QuerySpecification<Product> query = Spec.Query<Product>();
        query.Items["tenant"] = 7;

        query.Items["tenant"].ShouldBe(7);
        query.Clone().Items["tenant"].ShouldBe(7);
    }

    [Fact]
    public void PostProcess_Should_Run_Over_The_Results()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .OrderBy(p => p.Id)
            .Take(4)
            .PostProcess(products => products.Reverse());

        Ids(query.Evaluate(Products)).ShouldBe([4, 3, 2, 1]);
        query.PostProcessor.ShouldNotBeNull();
    }

    [Fact]
    public void A_Projected_Specification_Should_Be_Configurable_In_Its_Constructor()
    {
        new NamesOfInStock().Evaluate(Products).ShouldBe(["Desk", "Lamp", "Laptop", "Monitor"]);
        new NamesOfInStock().Apply(Products.AsQueryable()).ShouldBe(["Desk", "Lamp", "Laptop", "Monitor"]);
    }

    [Fact]
    public void SelectMany_Should_Flatten_Then_Page()
    {
        QuerySpecification<Product, string> labels = Spec.Query<Product>()
            .OrderBy(p => p.Id)
            .Skip(1)
            .Take(3)
            .SelectMany(p => p.Tags.Select(t => t.Label));

        labels.Evaluate(Products).ShouldBe(["work", "tech", "home"]);
        labels.Apply(Products.AsQueryable()).ShouldBe(["work", "tech", "home"]);
        labels.ToPagedResult(Products.AsQueryable()).TotalCount.ShouldBe(8);
    }

    [Fact]
    public void A_Projection_Should_Be_Set_Once_And_Be_Present()
    {
        QuerySpecification<Product, string> names = Spec.Query<Product>().Select(p => p.Name);

        Should.Throw<InvalidOperationException>(() => names.SelectMany(p => p.Tags.Select(t => t.Label)));
        Should.Throw<InvalidOperationException>(() => Spec.Query<Product>().SelectMany(p => p.Tags.Select(t => t.Label)).Select(p => p.Name));
        Should.Throw<InvalidOperationException>(() => new NoProjection().Evaluate(Products)).Message.ShouldContain("Select");
    }

    private sealed class NoProjection : QuerySpecification<Product, string>;

    [Fact]
    public void PostProcessResults_Should_Run_Over_The_Projected_Results()
    {
        QuerySpecification<Product, string> names = Spec.Query<Product>()
            .OrderBy(p => p.Id)
            .Select(p => p.Name)
            .PostProcessResults(results => results.Select(name => name.ToUpperInvariant()));

        names.Evaluate(Products).First().ShouldBe("LAPTOP");
    }

    [Fact]
    public void WithProjectionOf_Should_Combine_A_Filter_With_Another_Projection_Without_Changing_Either()
    {
        QuerySpecification<Product> cheap = Spec.Query<Product>().Where(p => p.Price < 100m).OrderBy(p => p.Id);
        NamesOfInStock names = new();

        QuerySpecification<Product, string> cheapNames = cheap.WithProjectionOf(names);
        cheap.Take(1);

        cheapNames.Evaluate(Products).ShouldBe(["Mouse", "Lamp"]);
        names.Evaluate(Products).Count().ShouldBe(4);
        Should.Throw<InvalidOperationException>(() => cheap.WithProjectionOf(new NoProjection()));
    }

    [Fact]
    public void Clone_Should_Be_Independent()
    {
        QuerySpecification<Product> original = Spec.Query<Product>()
            .Where(new InStock())
            .Search(p => p.Name, "%a%")
            .Include(p => p.Tags)
            .OrderBy(p => p.Price)
            .TagWith("original");

        QuerySpecification<Product> copy = original.Clone().Where(p => p.Price > 100m).Take(1).TagWith("copy").Include("Address");

        Ids(original.Evaluate(Products)).ShouldBe([4, 1]);
        Ids(copy.Evaluate(Products)).ShouldBe([1]);
        original.Tags.ShouldBe(["original"]);
        original.Includes.Count.ShouldBe(1);
        original.TakeCount.ShouldBeNull();
    }

    [Fact]
    public void Select_Should_Share_State_With_Its_Source()
    {
        QuerySpecification<Product> source = Spec.Query<Product>().OrderBy(p => p.Id);
        QuerySpecification<Product, string> names = source.Select(p => p.Name);

        source.Take(2);

        names.Evaluate(Products).ShouldBe(["Laptop", "Mouse"]);
        names.Clone().Take(1).Evaluate(Products).ShouldBe(["Laptop"]);
        names.Evaluate(Products).Count().ShouldBe(2);
    }

    [Fact]
    public void A_Chain_That_Continues_After_Select_Should_Stay_Projected()
    {
        QuerySpecification<Product, string> names = Spec.Query<Product>()
            .Select(p => p.Name)
            .Where(new InStock())
            .Where(p => p.Price < 1000m)
            .Search(p => p.Name, "%a%")
            .SearchFor("", p => p.Name)
            .OrderBy("price")
            .OrderByDescending(p => p.Price)
            .ThenBy(p => p.Id)
            .Skip(0)
            .Take(1)
            .TagWith("names")
            .AsNoTracking()
            .PostProcess(products => products);

        names.Evaluate(Products).ShouldBe(["Lamp"]);
        names.Apply(Products.AsQueryable()).ShouldBe(["Lamp"]);
    }

    [Fact]
    public void ToPagedResult_Should_Work_In_Memory()
    {
        PagedResult<Product> page = Spec.Query<Product>().Where(new InStock()).OrderBy(p => p.Id).Page(2, 3).ToPagedResult(Products);
        PagedResult<string> names = page.Map(p => p.Name);

        Ids(page.Items).ShouldBe([5]);
        page.TotalCount.ShouldBe(4);
        page.TotalPages.ShouldBe(2);
        names.Items.ShouldBe(["Monitor"]);
        names.TotalCount.ShouldBe(4);
        names.PageNumber.ShouldBe(2);
    }

    [Fact]
    public void Describe_Should_Summarise_The_Query()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .Where(p => p.Stock > 0)
            .Search(p => p.Name, "L%")
            .Include(p => p.Tags)
            .OrderByDescending(p => p.Price)
            .Skip(10)
            .Take(5);

        string description = query.Describe();

        description.ShouldBe("WHERE Stock > 0 SEARCH (Name LIKE 'L%') INCLUDE Tags ORDER BY Price DESC SKIP 10 TAKE 5");
        query.ToString().ShouldBe(description);
    }

    [Fact]
    public void A_Custom_Evaluator_Step_Should_Run_In_Its_Phase()
    {
        QueryEvaluator evaluator = QueryEvaluator.Default.With(new CheapOnlyStep());
        QuerySpecification<Product> query = Spec.Query<Product>().OrderBy(p => p.Id).Take(2);
        query.Items[CheapOnlyStep.Key] = 100m;

        Ids(evaluator.Evaluate(Products.AsQueryable(), query)).ShouldBe([2, 4]);
        evaluator.Evaluate(Products.AsQueryable(), query, criteriaOnly: true).Count().ShouldBe(2);
        evaluator.Steps.Select(s => s.Phase).ShouldBe(evaluator.Steps.Select(s => s.Phase).Order());
        QueryEvaluator.Default.Steps.Count.ShouldBe(4);
        evaluator.Replace<CheapOnlyStep>(WhereStep.Instance).Steps.OfType<CheapOnlyStep>().ShouldBeEmpty();
    }

    private sealed class CheapOnlyStep : IQueryEvaluationStep
    {
        public const string Key = "MaxPrice";

        public QueryEvaluationPhase Phase => QueryEvaluationPhase.Criteria;

        public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) =>
            specification.Items.TryGetValue(Key, out object? limit) && source is IQueryable<Product> products
                ? (IQueryable<T>)products.Where(p => p.Price < (decimal)limit!)
                : source;
    }

    [Fact]
    public void Page_Should_Accept_Either_Style_Of_Paging()
    {
        static IEnumerable<int> PageOf(PageRequest request) =>
            Ids(Spec.Query<Product>().OrderBy(p => p.Id).Page(request).Evaluate(Products));

        static string Describe(PageRequest request) => request switch
        {
            OffsetPage offset => $"page {offset.Number} of {offset.Size}",
            KeysetPage keyset => $"{keyset.Size} after {keyset.After ?? "the start"}"
        };

        PageOf(new OffsetPage(2, 2)).ShouldBe([3, 4]);
        PageOf(new KeysetPage(null, 2)).ShouldBe([1, 2]);
        PageOf(new KeysetPage(2, 2)).ShouldBe([3, 4]);
        PageOf(new KeysetPage("4", 5)).ShouldBe([5, 6]);
        Describe(new OffsetPage(2, 2)).ShouldBe("page 2 of 2");
        Describe(new KeysetPage(null, 10)).ShouldBe("10 after the start");
        Should.Throw<InvalidOperationException>(() => Spec.Query<Product>().Page(new KeysetPage(1, 2)));
    }

    [Fact]
    public void Operators_Should_Work_On_Values_Typed_As_The_Interface()
    {
        ISpecification<Product> inStock = Spec.Where<Product>(p => p.Stock > 0);
        ISpecification<Product> cheap = Spec.Where<Product>(p => p.Price < 100m);

        Ids(Products.Where((inStock & cheap).IsSatisfiedBy)).ShouldBe([4]);
        Ids(Products.Where((inStock | cheap).IsSatisfiedBy)).ShouldBe([1, 2, 3, 4, 5]);
        Ids(Products.Where((inStock ^ cheap).IsSatisfiedBy)).ShouldBe([1, 2, 3, 5]);
        Ids(Products.Where((!inStock).IsSatisfiedBy)).ShouldBe([2, 6]);
        Ids(Products.AsQueryable().Where((inStock & !cheap).ToExpression())).ShouldBe([1, 3, 5]);

        // A class-typed operand still binds to the operators declared on Specification<T>.
        Specification<Product> viaClass = new InStock() & cheap;
        Ids(Products.Where(viaClass.IsSatisfiedBy)).ShouldBe([4]);
    }

    [Fact]
    public void A_Queryable_Should_Be_Indexable_By_A_Query_Specification()
    {
        QuerySpecification<Product> cheapest = Spec.Query<Product>().OrderBy(p => p.Price).Take(2);

        Ids(Products.AsQueryable()[cheapest]).ShouldBe([2, 4]);
        Ids(Products.AsQueryable().Apply(cheapest)).ShouldBe([2, 4]);
    }

    [Fact]
    public void An_Array_Contains_Written_In_Current_CSharp_Should_Evaluate_Everywhere()
    {
        // From C# 14 this lambda holds a span-based call, which the expression interpreter rejects.
        int[] wanted = [2, 5];
        ISpecification<Product> specification = Spec.Where<Product>(p => wanted.Contains(p.Id));

        Ids(Products.Where(specification.IsSatisfiedBy)).ShouldBe([2, 5]);
        specification.ToExpression().Compile(preferInterpretation: true)(Products[1]).ShouldBeTrue();
        specification.Trace(Products[1]).IsSatisfied.ShouldBeTrue();
        specification.ToExpression().ToString().ShouldNotContain("op_Implicit");
    }

    private sealed class WantedProducts(int[] wanted) : Specification<Product>
    {
        public override Expression<Func<Product, bool>> ToExpression() => p => wanted.Contains(p.Id);
    }

    [Fact]
    public void A_Specification_Class_Using_Array_Contains_Should_Trace_Filter_And_Query()
    {
        // A class returns its lambda as written, span call included, so each consumer of the
        // expression has to cope with it.
        WantedProducts specification = new([2, 5]);

        specification.IsSatisfiedBy(Products[1]).ShouldBeTrue();
        specification.Trace(Products[1]).IsSatisfied.ShouldBeTrue();
        specification.Trace(Products[0]).IsSatisfied.ShouldBeFalse();
        Ids(Products.AsQueryable().Where(specification)).ShouldBe([2, 5]);
        Ids(Spec.Query<Product>().Where(specification).Apply(Products.AsQueryable())).ShouldBe([2, 5]);
        Ids(Spec.Query<Product>().Where(specification).Evaluate(Products)).ShouldBe([2, 5]);
    }
}
