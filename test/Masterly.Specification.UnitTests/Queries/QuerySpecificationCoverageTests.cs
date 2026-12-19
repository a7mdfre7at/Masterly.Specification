using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class QuerySpecificationCoverageTests
{
    private sealed record Line(string Sku, int Quantity);

    private sealed record Order(int Id, string Customer, decimal Total, List<Line> Lines);

    private static readonly List<Order> Orders =
    [
        new(1, "Alice", 120m, [new("A", 1), new("B", 2)]),
        new(2, "Bob", 40m, [new("C", 3)]),
        new(3, "Carol", 300m, []),
        new(4, "Dave", 75m, [new("D", 4), new("E", 5)])
    ];

    // A projection declared in a derived constructor, which is the one place SelectMany can be
    // called on a projected specification.
    private sealed class LinesOfBigOrders : QuerySpecification<Order, Line>
    {
        public LinesOfBigOrders()
        {
            Where(o => o.Total > 50m);
            SelectMany(o => o.Lines);
        }
    }

    [Fact]
    public void SearchFor_Should_Reject_A_Null_Field()
    {
        var exception = Should.Throw<ArgumentNullException>(
            () => Spec.Query<Order>().SearchFor("al", o => o.Customer, (Expression<Func<Order, string?>>)null!));

        exception.ParamName.ShouldBe("fields");
    }

    [Fact]
    public void Page_Should_Reject_An_Empty_Page_Request()
    {
        Should.Throw<ArgumentException>(() => Spec.Query<Order>().Page(default(PageRequest))).ParamName.ShouldBe("request");
        Should.Throw<ArgumentException>(() => Spec.Query<Order>().Select(o => o.Id).Page(default(PageRequest))).ParamName.ShouldBe("request");
    }

    [Fact]
    public void Describe_Should_Include_The_Keyset_Position()
    {
        var query = Spec.Query<Order>().OrderBy(o => o.Id).SeekAfter(2).Take(5);

        query.Describe().ShouldBe("ORDER BY Id AFTER Id > 2 TAKE 5");
        query.Evaluate(Orders).Select(o => o.Id).ShouldBe([3, 4]);
    }

    [Fact]
    public void Describe_Should_Show_A_Text_Keyset_Position()
    {
        var query = Spec.Query<Order>().OrderByDescending(o => o.Customer).SeekAfter("Carol");

        query.Describe().ShouldBe("ORDER BY Customer DESC AFTER Customer == null || String.Compare(Customer, \"Carol\") < 0");
        query.Evaluate(Orders).Select(o => o.Customer).ShouldBe(["Bob", "Alice"]);
    }

    [Fact]
    public void SelectMany_In_A_Derived_Constructor_Should_Flatten_The_Results()
    {
        var query = new LinesOfBigOrders();

        query.ManySelector.ShouldNotBeNull();
        query.Selector.ShouldBeNull();
        query.Evaluate(Orders).Select(l => l.Sku).ShouldBe(["A", "B", "D", "E"]);
        query.Apply(Orders).Select(l => l.Sku).ShouldBe(["A", "B", "D", "E"]);
    }

    [Fact]
    public void SelectMany_Should_Be_Rejected_After_Select()
    {
        var projected = Spec.Query<Order>().Select(o => o.Lines.First());

        Should.Throw<InvalidOperationException>(() => projected.SelectMany(o => o.Lines))
            .Message.ShouldContain("Use either Select or SelectMany");
    }

    [Fact]
    public void Apply_On_An_Enumerable_Should_Project_The_Results()
    {
        var query = Spec.Query<Order>().Where(o => o.Total > 50m).OrderByDescending(o => o.Total).Select(o => o.Customer);

        query.Apply(Orders).ShouldBe(["Carol", "Alice", "Dave"]);
    }

    [Fact]
    public void Ordering_And_Paging_After_Select_Should_Stay_Projected()
    {
        var projected = Spec.Query<Order>().Select(o => o.Customer);

        projected.OrderBy(o => o.Total).ThenByDescending(o => o.Id).ShouldBeSameAs(projected);
        projected.Page(2, 2).ShouldBeSameAs(projected);
        projected.Evaluate(Orders).ShouldBe(["Alice", "Carol"]);

        projected.Page(new OffsetPage(1, 3)).ShouldBeSameAs(projected);
        projected.Evaluate(Orders).ShouldBe(["Bob", "Dave", "Alice"]);
    }

    [Fact]
    public void Keyset_Paging_After_Select_Should_Stay_Projected()
    {
        var projected = Spec.Query<Order>().Select(o => o.Customer).OrderBy(o => o.Id);

        projected.SeekAfter(1).ShouldBeSameAs(projected);
        projected.Evaluate(Orders).ShouldBe(["Bob", "Carol", "Dave"]);

        projected.Page(new KeysetPage(3, 10)).ShouldBeSameAs(projected);
        projected.Evaluate(Orders).ShouldBe(["Dave"]);
        projected.TakeCount.ShouldBe(10);
    }

    [Fact]
    public void Provider_Options_After_Select_Should_Stay_Projected()
    {
        var projected = Spec.Query<Order>().Select(o => o.Total);

        projected.Include("Lines").ShouldBeSameAs(projected);
        projected.AsNoTrackingWithIdentityResolution().ShouldBeSameAs(projected);
        projected.Tracking.ShouldBe(QueryTracking.NoTrackingWithIdentityResolution);
        projected.AsTracking().ShouldBeSameAs(projected);
        projected.Tracking.ShouldBe(QueryTracking.Tracking);
        projected.AsSplitQuery().ShouldBeSameAs(projected);
        projected.IgnoreQueryFilters().ShouldBeSameAs(projected);
        projected.IgnoreAutoIncludes().ShouldBeSameAs(projected);

        projected.Includes.ShouldHaveSingleItem().ShouldBeOfType<StringInclude>().Path.ShouldBe("Lines");
        projected.IsSplitQuery.ShouldBeTrue();
        projected.IgnoresQueryFilters.ShouldBeTrue();
        projected.IgnoresAutoIncludes.ShouldBeTrue();
    }

    [Fact]
    public void Caching_After_Select_Should_Stay_Projected()
    {
        var projected = Spec.Query<Order>().Select(o => o.Id);

        projected.WithCacheKey("orders").ShouldBeSameAs(projected);
        projected.CacheKey.ShouldBe("orders");

        projected.EnableCache("OrdersBy", "Alice", 2).ShouldBeSameAs(projected);
        projected.CacheKey.ShouldBe("OrdersBy-Alice-2");

        projected.CacheFor(TimeSpan.FromMinutes(5)).ShouldBeSameAs(projected);
        projected.CacheDuration.ShouldBe(TimeSpan.FromMinutes(5));
    }
}
