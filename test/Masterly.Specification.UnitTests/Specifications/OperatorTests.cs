using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class OperatorTests
{
    private record Customer(string Name, int Age, long Balance, bool IsBanned);

    private class AdultSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
    }

    private class PremiumSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= 100000;
    }

    private class MinimumAgeSpecification : Specification<Customer>
    {
        public int MinimumAge { get; set; }

        public int ExpressionsBuilt { get; private set; }

        public override Expression<Func<Customer, bool>> ToExpression()
        {
            ExpressionsBuilt++;
            return c => c.Age >= MinimumAge;
        }
    }

    private class SwitchingSpecification : Specification<Customer>
    {
        public bool RequireBanned { get; set; }

        public override Expression<Func<Customer, bool>> ToExpression()
        {
            if (RequireBanned)
                return c => c.IsBanned;

            return c => c.Age >= 18;
        }
    }

    private readonly IQueryable<Customer> _customers = new[]
    {
        new Customer("Minor", 15, 500, false),
        new Customer("Adult", 30, 500, false),
        new Customer("RichMinor", 16, 200000, false),
        new Customer("RichAdult", 45, 300000, false),
        new Customer("BannedAdult", 50, 900000, true)
    }.AsQueryable();

    [Fact]
    public void And_Operator_Should_Require_Both_Specifications()
    {
        Specification<Customer> spec = new AdultSpecification() & new PremiumSpecification();

        _customers.Where(spec).Select(c => c.Name).ShouldBe(["RichAdult", "BannedAdult"], ignoreOrder: true);
    }

    [Fact]
    public void Or_Operator_Should_Require_Either_Specification()
    {
        Specification<Customer> spec = new AdultSpecification() | new PremiumSpecification();

        _customers.Where(spec).Select(c => c.Name)
            .ShouldBe(["Adult", "RichMinor", "RichAdult", "BannedAdult"], ignoreOrder: true);
    }

    [Fact]
    public void Not_Operator_Should_Negate_Specification()
    {
        Specification<Customer> spec = !new AdultSpecification();

        _customers.Where(spec).Select(c => c.Name).ShouldBe(["Minor", "RichMinor"], ignoreOrder: true);
    }

    [Fact]
    public void Xor_Operator_Should_Require_Exactly_One_Specification()
    {
        Specification<Customer> spec = new AdultSpecification() ^ new PremiumSpecification();

        _customers.Where(spec).Select(c => c.Name).ShouldBe(["Adult", "RichMinor"], ignoreOrder: true);
    }

    [Fact]
    public void Operators_Should_Follow_CSharp_Precedence()
    {
        Specification<Customer> banned = new ExpressionSpecification<Customer>(c => c.IsBanned);

        // & binds tighter than |, so this is Premium OR (Adult AND NOT banned).
        Specification<Customer> spec = new PremiumSpecification() | new AdultSpecification() & !banned;

        _customers.Where(spec).Select(c => c.Name)
            .ShouldBe(["Adult", "RichMinor", "RichAdult", "BannedAdult"], ignoreOrder: true);
    }

    [Fact]
    public void Operators_Should_Accept_Interface_Typed_Operand_On_Either_Side()
    {
        ISpecification<Customer> premium = Spec.Where<Customer>(c => c.Balance >= 100000);

        Specification<Customer> left = premium & new AdultSpecification();
        Specification<Customer> right = new AdultSpecification() & premium;

        _customers.Count(left).ShouldBe(2);
        _customers.Count(right).ShouldBe(2);
    }

    [Fact]
    public void Operators_Should_Reject_Null_Operand()
    {
        Specification<Customer> adult = new AdultSpecification();
        Specification<Customer> missing = null!;

        Should.Throw<ArgumentNullException>(() => adult & missing);
        Should.Throw<ArgumentNullException>(() => !missing);
    }

    [Fact]
    public void AsSpecification_Should_Enable_Operators_On_Interface_Typed_Specifications()
    {
        ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18);
        ISpecification<Customer> banned = Spec.Where<Customer>(c => c.IsBanned);

        Specification<Customer> spec = adult.AsSpecification() & !banned.AsSpecification();

        _customers.Where(spec).Select(c => c.Name).ShouldBe(["Adult", "RichAdult"], ignoreOrder: true);
    }

    [Fact]
    public void IsSatisfiedBy_Should_See_State_Changes_Between_Calls()
    {
        MinimumAgeSpecification spec = new() { MinimumAge = 18 };
        Customer customer = new("Adult", 30, 500, false);

        spec.IsSatisfiedBy(customer).ShouldBeTrue();

        spec.MinimumAge = 40;

        spec.IsSatisfiedBy(customer).ShouldBeFalse();
    }

    [Fact]
    public void IsSatisfiedBy_Should_Follow_Expression_When_Its_Shape_Changes()
    {
        SwitchingSpecification spec = new();
        Customer customer = new("Adult", 30, 500, false);

        spec.IsSatisfiedBy(customer).ShouldBeTrue();

        spec.RequireBanned = true;
        spec.IsSatisfiedBy(customer).ShouldBeFalse();

        spec.RequireBanned = false;
        spec.IsSatisfiedBy(customer).ShouldBeTrue();
    }

    [Fact]
    public void IsSatisfiedBy_Should_Agree_With_Expression_For_Every_Item()
    {
        Specification<Customer> spec = (new AdultSpecification() | new PremiumSpecification()) & !Spec.Where<Customer>(c => c.IsBanned).AsSpecification();
        Func<Customer, bool> compiled = spec.ToExpression().Compile();

        foreach (Customer customer in _customers)
        {
            // Twice, so the second call exercises the reused delegate.
            spec.IsSatisfiedBy(customer).ShouldBe(compiled(customer));
            spec.IsSatisfiedBy(customer).ShouldBe(compiled(customer));
        }
    }
}
