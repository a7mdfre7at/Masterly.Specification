namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// break-it pass 3 sanity checks (expected to pass): the rebuilt mapping combinators and
/// Scorecard.AtLeast agree between SQL and memory on the shop.
/// </summary>
public sealed class BreakItP3CompositionSanityTests : IDisposable
{
    public interface IHasAge
    {
        int Age { get; }
    }

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private void Agree(ISpecification<Customer> specification, string label)
    {
        using ShopContext context = _database.CreateContext();
        List<Customer> all = context.Customers.Include(c => c.Orders).ThenInclude(o => o.Items).AsSplitQuery().ToList();

        List<string> inMemory = all.Where(specification.IsSatisfiedBy).Select(c => c.Name).Order().ToList();
        List<string> inSql = context.Customers.Where(specification).Select(c => c.Name).ToList().Order().ToList();

        inSql.ShouldBe(inMemory, label);
    }

    [Fact]
    public void Mapping_Combinators_Should_Agree_Between_Sql_And_Memory()
    {
        ISpecification<OrderItem> bulk = Spec.Where<OrderItem>(i => i.Quantity > 1);
        ISpecification<Order> large = Spec.Where<Order>(o => o.Total > 100);
        ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18);

        Agree(bulk.ForAny<Order, OrderItem>(o => o.Items).ForAny<Customer, Order>(c => c.Orders), "any any");
        Agree(bulk.ForAll<Order, OrderItem>(o => o.Items).ForAll<Customer, Order>(c => c.Orders), "all all");
        Agree(bulk.ForNone<Order, OrderItem>(o => o.Items).ForAny<Customer, Order>(c => c.Orders), "none any");
        Agree(bulk.ForAny<Order, OrderItem>(o => o.Items).And(large).ForAny<Customer, Order>(c => c.Orders).And(adult), "mixed");
        Agree(adult.On<Order, Customer>(o => o.Customer!).ForAny<Customer, Order>(c => c.Orders), "on then any");
        Agree(adult.Narrow<Customer, Customer>().Widen<Customer, Customer>(), "narrow widen");
        Agree(Property<Customer>.For(c => c.Email).GreaterThan("b").On<Order, Customer>(o => o.Customer!).ForAll<Customer, Order>(c => c.Orders), "string compare under all");
        Agree(Property<Customer>.For(c => c.Email).InRange("b", "e").Not(), "not in range");
    }

    [Fact]
    public void Scorecard_AtLeast_Should_Agree_Between_Sql_And_Memory()
    {
        bool enforce = false;
        ISpecification<Order> large = Spec.Where<Order>(o => o.Total > 100);
        Scorecard<Customer> scorecard = Scorecard.For<Customer>()
            .Add(large.ForAny<Customer, Order>(c => c.Orders), 2.5, "Has a large order")
            .Add(Spec.Where<Customer>(c => c.Tier == Tier.Gold).OnlyWhen(() => enforce), 1.5, "Gold")
            .Add(Property<Customer>.For(c => c.Email).LessThan("c"), -1, "Early e-mail");

        ISpecification<Customer> passes = scorecard.AtLeast(2.5);
        Agree(passes, "before");

        enforce = true;
        Agree(passes, "after switching");

        scorecard.Add(c => c.IsActive, 3, "Active");
        Agree(passes, "after adding");

        using ShopContext context = _database.CreateContext();
        List<Customer> all = context.Customers.Include(c => c.Orders).ToList();
        foreach (Customer customer in all)
            passes.IsSatisfiedBy(customer).ShouldBe(scorecard.Score(customer) >= 2.5, customer.Name);
    }
}
