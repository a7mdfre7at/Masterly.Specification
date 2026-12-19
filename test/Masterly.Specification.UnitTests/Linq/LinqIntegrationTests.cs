using System.Linq.Expressions;
using Masterly.Specification;
using Shouldly;

// Deliberately outside the Masterly.Specification namespace: extension methods are then found at the same
// level as System.Linq's, which is how consuming code sees them and where overload ambiguity would surface.
namespace Consumer.Tests;

public class LinqIntegrationTests
{
    private record Customer(string Name, int Age, long Balance);

    private class AdultSpecification : Specification<Customer>
    {
        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
    }

    private class CountingSpecification : Specification<Customer>
    {
        public int Evaluations { get; private set; }

        public override bool IsSatisfiedBy(Customer obj)
        {
            Evaluations++;
            return base.IsSatisfiedBy(obj);
        }

        public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
    }

    private static readonly Customer[] Customers =
    [
        new("Minor", 15, 500),
        new("Adult", 30, 500),
        new("RichMinor", 16, 200000),
        new("RichAdult", 45, 300000)
    ];

    private readonly IQueryable<Customer> _query = Customers.AsQueryable();
    private readonly List<Customer> _list = Customers.ToList();

    private static readonly ISpecification<Customer> Rich = Spec.Where<Customer>(c => c.Balance >= 100000);

    [Fact]
    public void Queryable_Where_Should_Accept_An_Interface_Typed_Specification()
    {
        IQueryable<Customer> result = _query.Where(Rich);

        result.Select(c => c.Name).ShouldBe(["RichMinor", "RichAdult"]);
    }

    [Fact]
    public void Queryable_Operators_Should_Accept_A_Class_Typed_Specification_Without_Ambiguity()
    {
        AdultSpecification adult = new();
        Specification<Customer> asBase = adult;

        _query.Where(adult).Count().ShouldBe(2);
        _query.Where(asBase).Count().ShouldBe(2);
        _query.Any(adult).ShouldBeTrue();
        _query.All(adult).ShouldBeFalse();
        _query.Count(adult).ShouldBe(2);
        _query.Where(new AdultSpecification() & Rich).Select(c => c.Name).ShouldBe(["RichAdult"]);
    }

    [Fact]
    public void Queryable_Operators_Should_Still_Accept_Plain_Lambdas()
    {
        _query.Where(c => c.Age >= 18).Count().ShouldBe(2);
        _query.Any(c => c.Age > 40).ShouldBeTrue();
        _query.Count(c => c.Balance > 1000).ShouldBe(2);
    }

    [Fact]
    public void Queryable_Where_Should_Stay_A_Query()
    {
        IQueryable<Customer> result = _query.Where(Rich).Where(new AdultSpecification());

        result.Expression.ToString().ShouldContain("Where");
        result.Single().Name.ShouldBe("RichAdult");
    }

    [Fact]
    public void Queryable_WhereNot_Any_All_And_Count_Should_Use_The_Specification()
    {
        _query.WhereNot(Rich).Select(c => c.Name).ShouldBe(["Minor", "Adult"]);
        _query.Any(Rich).ShouldBeTrue();
        _query.All(Rich).ShouldBeFalse();
        _query.Count(Rich).ShouldBe(2);
    }

    [Fact]
    public void Enumerable_Operators_Should_Accept_Specifications()
    {
        AdultSpecification adult = new();

        _list.Where(adult).Select(c => c.Name).ShouldBe(["Adult", "RichAdult"]);
        _list.Where(Rich).Select(c => c.Name).ShouldBe(["RichMinor", "RichAdult"]);
        _list.WhereNot(Rich).Select(c => c.Name).ShouldBe(["Minor", "Adult"]);
        _list.Any(Rich).ShouldBeTrue();
        _list.All(Rich).ShouldBeFalse();
        _list.Count(adult).ShouldBe(2);
    }

    [Fact]
    public void Enumerable_Where_Should_Be_Lazy_And_Go_Through_IsSatisfiedBy()
    {
        CountingSpecification spec = new();

        IEnumerable<Customer> result = _list.Where(spec);
        spec.Evaluations.ShouldBe(0);

        result.Count().ShouldBe(2);
        spec.Evaluations.ShouldBe(4);
    }

    [Fact]
    public void Partition_Should_Split_A_Sequence_In_One_Pass()
    {
        CountingSpecification spec = new();

        (IReadOnlyList<Customer> satisfied, IReadOnlyList<Customer> unsatisfied) = _list.Partition(spec);

        satisfied.Select(c => c.Name).ShouldBe(["Adult", "RichAdult"]);
        unsatisfied.Select(c => c.Name).ShouldBe(["Minor", "RichMinor"]);
        spec.Evaluations.ShouldBe(4);
    }

    [Fact]
    public void Operators_Should_Reject_A_Null_Specification()
    {
        ISpecification<Customer> missing = null!;

        Should.Throw<ArgumentNullException>(() => _query.Where(missing));
        Should.Throw<ArgumentNullException>(() => _list.Where(missing));
    }
}
