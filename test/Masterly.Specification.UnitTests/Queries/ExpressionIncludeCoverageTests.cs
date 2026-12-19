using Shouldly;

namespace Masterly.Specification.UnitTests;

public class ExpressionIncludeCoverageTests
{
    private sealed class Line
    {
        public string Sku { get; set; } = "";
    }

    private sealed class Address
    {
        public string City { get; set; } = "";
    }

    private sealed class Order
    {
        public Address Shipping { get; set; } = new();

        public List<Line> Lines { get; set; } = [];
    }

    private sealed class Customer
    {
        public Address Home { get; set; } = new();

        public List<Order> Orders { get; set; } = [];
    }

    private static string PathOf<TProperty>(System.Linq.Expressions.Expression<Func<Customer, TProperty>> navigation) =>
        Spec.Query<Customer>().Include(navigation).Includes.ShouldHaveSingleItem().Path;

    [Fact]
    public void Path_Should_Join_Nested_Members()
    {
        PathOf(c => c.Home.City).ShouldBe("Home.City");
    }

    [Fact]
    public void Path_Should_Look_Through_Conversions()
    {
        PathOf(c => (IEnumerable<Order>)c.Orders).ShouldBe("Orders");
        PathOf(c => c.Orders as IReadOnlyList<Order>).ShouldBe("Orders");
        PathOf(c => (object)c.Home).ShouldBe("Home");
    }

    [Fact]
    public void Path_Should_Read_Through_Static_And_Instance_Calls()
    {
        PathOf(c => c.Orders.Where(o => o.Lines.Count > 0)).ShouldBe("Orders");
        PathOf(c => c.Orders.GetRange(0, 1)).ShouldBe("Orders");
    }

    [Fact]
    public void Path_Should_Fall_Back_To_The_Expression_Text()
    {
        PathOf(c => c).ShouldBe("c");
    }

    [Fact]
    public void Path_Should_Join_Every_ThenInclude_Step()
    {
        var query = Spec.Query<Customer>();
        query.Include(c => c.Orders).ThenInclude(o => o.Shipping).ThenInclude(a => a.City);

        var include = query.Includes.ShouldHaveSingleItem().ShouldBeOfType<ExpressionInclude>();

        include.Path.ShouldBe("Orders.Shipping.City");
        include.ToString().ShouldBe("Orders.Shipping.City");
        include.Steps.Count.ShouldBe(3);
    }
}
