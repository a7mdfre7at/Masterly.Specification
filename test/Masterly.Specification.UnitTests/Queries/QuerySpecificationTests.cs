using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class QuerySpecificationTests
{
    private record Product(int Id, string Name, string Category, decimal Price, int Stock);

    private record ProductSummary(string Name, decimal Price);

    private class InStockSpecification : Specification<Product>
    {
        public override Expression<Func<Product, bool>> ToExpression() => p => p.Stock > 0;
    }

    private readonly IQueryable<Product> _products = new[]
    {
        new Product(1, "Laptop", "Electronics", 1200m, 5),
        new Product(2, "Phone", "Electronics", 800m, 0),
        new Product(3, "Desk", "Furniture", 300m, 12),
        new Product(4, "Chair", "Furniture", 150m, 30),
        new Product(5, "Monitor", "Electronics", 300m, 7),
        new Product(6, "Lamp", "Furniture", 40m, 0),
        new Product(7, "Cable", "Electronics", 10m, 100)
    }.AsQueryable();

    [Fact]
    public void Apply_Should_Filter_By_The_Criteria()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().Where(new InStockSpecification());

        query.Apply(_products).Select(p => p.Id).ShouldBe([1, 3, 4, 5, 7]);
    }

    [Fact]
    public void Where_Should_Combine_Several_Filters_With_And()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .Where(new InStockSpecification())
            .Where(p => p.Category == "Electronics")
            .Where(Spec.Where<Product>(p => p.Price < 1000m));

        query.Apply(_products).Select(p => p.Id).ShouldBe([5, 7]);
        query.Criteria.IsSatisfiedBy(_products.First()).ShouldBeFalse();
    }

    [Fact]
    public void Apply_Without_Criteria_Should_Return_Everything()
    {
        Spec.Query<Product>().Apply(_products).Count().ShouldBe(7);
        Spec.Query<Product>().Criteria.IsSatisfiedBy(_products.First()).ShouldBeTrue();
    }

    [Fact]
    public void OrderBy_And_ThenBy_Should_Sort_By_Several_Keys()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .OrderBy(p => p.Category)
            .ThenByDescending(p => p.Price)
            .ThenBy(p => p.Name);

        query.Apply(_products).Select(p => p.Name)
            .ShouldBe(["Laptop", "Phone", "Monitor", "Cable", "Desk", "Chair", "Lamp"]);
        query.Orderings.Select(o => o.Descending).ShouldBe([false, true, false]);
    }

    [Fact]
    public void OrderBy_Should_Replace_An_Earlier_Ordering()
    {
        QuerySpecification<Product> query = Spec.Query<Product>()
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .OrderByDescending(p => p.Price);

        query.Orderings.Count.ShouldBe(1);
        query.Apply(_products).First().Name.ShouldBe("Laptop");
    }

    [Fact]
    public void ThenBy_Without_OrderBy_Should_Act_As_The_Primary_Sort()
    {
        Spec.Query<Product>().ThenBy(p => p.Price).Apply(_products).First().Name.ShouldBe("Cable");
    }

    [Fact]
    public void Skip_And_Take_Should_Limit_The_Results()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().OrderBy(p => p.Id).Skip(2).Take(3);

        query.Apply(_products).Select(p => p.Id).ShouldBe([3, 4, 5]);
    }

    [Fact]
    public void Page_Should_Select_A_One_Based_Page()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().OrderBy(p => p.Id).Page(2, 3);

        query.SkipCount.ShouldBe(3);
        query.TakeCount.ShouldBe(3);
        query.Apply(_products).Select(p => p.Id).ShouldBe([4, 5, 6]);
    }

    [Fact]
    public void Paging_Should_Reject_Invalid_Arguments()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Spec.Query<Product>().Page(0, 10));
        Should.Throw<ArgumentOutOfRangeException>(() => Spec.Query<Product>().Page(1, 0));
        Should.Throw<ArgumentOutOfRangeException>(() => Spec.Query<Product>().Skip(-1));
        Should.Throw<ArgumentOutOfRangeException>(() => Spec.Query<Product>().Take(-1));
    }

    [Fact]
    public void Select_Should_Project_The_Results()
    {
        QuerySpecification<Product, ProductSummary> query = Spec.Query<Product>()
            .Where(p => p.Category == "Furniture")
            .OrderByDescending(p => p.Price)
            .Take(2)
            .Select(p => new ProductSummary(p.Name, p.Price));

        query.Apply(_products).ShouldBe([new ProductSummary("Desk", 300m), new ProductSummary("Chair", 150m)]);
    }

    [Fact]
    public void Apply_Should_Build_A_Query_Rather_Than_Enumerate()
    {
        IQueryable<Product> result = Spec.Query<Product>().Where(new InStockSpecification()).OrderBy(p => p.Price).Page(1, 2).Apply(_products);

        string expression = result.Expression.ToString();
        expression.ShouldContain("Where");
        expression.ShouldContain("OrderBy");
        expression.ShouldContain("Skip");
        expression.ShouldContain("Take");
    }

    [Fact]
    public void Apply_Should_Work_On_In_Memory_Sequences_And_As_An_Extension()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().Where(new InStockSpecification()).OrderBy(p => p.Price).Take(2);
        List<Product> list = _products.ToList();

        query.Apply(list).Select(p => p.Name).ShouldBe(["Cable", "Chair"]);
        _products.Apply(query).Select(p => p.Name).ShouldBe(["Cable", "Chair"]);
        _products.Apply(query.Select(p => p.Name)).ShouldBe(["Cable", "Chair"]);
    }

    [Fact]
    public void ApplyCriteria_Should_Ignore_Ordering_And_Paging()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().Where(new InStockSpecification()).OrderBy(p => p.Price).Page(1, 2);

        query.ApplyCriteria(_products).Count().ShouldBe(5);
    }

    [Fact]
    public void ToPagedResult_Should_Return_The_Page_And_The_Total()
    {
        QuerySpecification<Product> query = Spec.Query<Product>().Where(new InStockSpecification()).OrderBy(p => p.Id).Page(2, 2);

        PagedResult<Product> page = query.ToPagedResult(_products);

        page.Items.Select(p => p.Id).ShouldBe([4, 5]);
        page.TotalCount.ShouldBe(5);
        page.PageNumber.ShouldBe(2);
        page.PageSize.ShouldBe(2);
        page.TotalPages.ShouldBe(3);
        page.HasPreviousPage.ShouldBeTrue();
        page.HasNextPage.ShouldBeTrue();
    }

    [Fact]
    public void ToPagedResult_Without_Paging_Should_Be_A_Single_Page()
    {
        PagedResult<Product> page = Spec.Query<Product>().Where(new InStockSpecification()).ToPagedResult(_products);

        page.Items.Count.ShouldBe(5);
        page.PageNumber.ShouldBe(1);
        page.TotalPages.ShouldBe(1);
        page.HasNextPage.ShouldBeFalse();
        page.HasPreviousPage.ShouldBeFalse();
    }
}
