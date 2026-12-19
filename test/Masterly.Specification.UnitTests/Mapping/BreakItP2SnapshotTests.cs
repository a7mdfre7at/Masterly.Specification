using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 2: OnlyWhen(Func&lt;bool&gt;) is documented to read its condition at every evaluation, but
/// the mapping combinators and Scorecard.AtLeast freeze whatever it returned when they were called.
/// </summary>
public class BreakItP2SnapshotTests
{
    private class Customer
    {
        public bool IsActive { get; set; }
    }

    private sealed class VipCustomer : Customer;

    private sealed class Order
    {
        public Customer Customer { get; set; } = new();
        public List<Customer> Contacts { get; set; } = [];
    }

    [Fact]
    public void OnlyWhen_Should_Keep_Following_Its_Condition_After_On()
    {
        bool enforce = false;
        ISpecification<Customer> active = Spec.Where<Customer>(c => c.IsActive).OnlyWhen(() => enforce);
        ISpecification<Order> mapped = active.On<Order, Customer>(o => o.Customer);
        Order order = new() { Customer = new Customer { IsActive = false } };

        mapped.IsSatisfiedBy(order).ShouldBeTrue();

        enforce = true;

        active.IsSatisfiedBy(order.Customer).ShouldBeFalse();
        mapped.IsSatisfiedBy(order).ShouldBeFalse();
    }

    [Fact]
    public void OnlyWhen_Should_Keep_Following_Its_Condition_After_ForAll()
    {
        bool enforce = false;
        ISpecification<Customer> active = Spec.Where<Customer>(c => c.IsActive).OnlyWhen(() => enforce);
        ISpecification<Order> allContactsActive = active.ForAll<Order, Customer>(o => o.Contacts);
        Order order = new() { Contacts = [new Customer { IsActive = false }] };

        allContactsActive.IsSatisfiedBy(order).ShouldBeTrue();

        enforce = true;

        allContactsActive.IsSatisfiedBy(order).ShouldBeFalse();
    }

    [Fact]
    public void OnlyWhen_Should_Keep_Following_Its_Condition_After_Narrow()
    {
        bool enforce = false;
        ISpecification<Customer> active = Spec.Where<Customer>(c => c.IsActive).OnlyWhen(() => enforce);
        ISpecification<VipCustomer> narrowed = active.Narrow<Customer, VipCustomer>();
        VipCustomer vip = new() { IsActive = false };

        narrowed.IsSatisfiedBy(vip).ShouldBeTrue();

        enforce = true;

        narrowed.IsSatisfiedBy(vip).ShouldBeFalse();
    }

    [Fact]
    public void Scorecard_AtLeast_Should_Agree_With_Score_After_A_Condition_Changes()
    {
        bool enforce = false;
        ISpecification<Customer> inactive = Spec.Where<Customer>(c => !c.IsActive).SkipWhen(() => !enforce);
        Scorecard<Customer> scorecard = Scorecard.For<Customer>().Add(inactive, 10, "Inactive or not checked");
        ISpecification<Customer> passes = scorecard.AtLeast(10);
        Customer customer = new() { IsActive = true };

        passes.IsSatisfiedBy(customer).ShouldBeTrue();

        enforce = true;

        scorecard.Score(customer).ShouldBe(0);
        passes.IsSatisfiedBy(customer).ShouldBe(scorecard.Score(customer) >= 10);
    }
}
