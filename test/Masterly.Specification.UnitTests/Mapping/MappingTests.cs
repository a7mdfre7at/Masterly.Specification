using Shouldly;

namespace Masterly.Specification.UnitTests;

public class MappingTests
{
    private record Address(string City, string Country);

    private record Order(int Id, decimal Total, bool IsPaid);

    private record Customer(string Name, Address Address, List<Order> Orders, Guid TenantId);

    private class Animal
    {
        public string Name { get; init; } = "";
        public bool IsAlive { get; init; } = true;
    }

    private class Dog : Animal
    {
        public int AgeInMonths { get; init; }
    }

    private class Cat : Animal
    {
    }

    private static readonly Guid TenantA = Guid.NewGuid();
    private static readonly Guid TenantB = Guid.NewGuid();

    private readonly IQueryable<Customer> _customers = new[]
    {
        new Customer("Ali", new Address("Amman", "Jordan"), new List<Order> { new(1, 50m, true), new(2, 900m, true) }, TenantA),
        new Customer("Bea", new Address("Berlin", "Germany"), new List<Order> { new(3, 20m, false) }, TenantA),
        new Customer("Cem", new Address("Amman", "Jordan"), new List<Order>(), TenantB),
        new Customer("Dan", new Address("Irbid", "Jordan"), new List<Order> { new(4, 700m, true), new(5, 800m, true) }, TenantB)
    }.AsQueryable();

    private static readonly ISpecification<Address> InAmman = Spec.Where<Address>(a => a.City == "Amman");
    private static readonly ISpecification<Order> HighValue = Spec.Where<Order>(o => o.Total > 500m);

    [Fact]
    public void On_Should_Apply_A_Child_Specification_To_The_Parent()
    {
        ISpecification<Customer> spec = InAmman.On((Customer c) => c.Address);

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Ali", "Cem"]);
    }

    [Fact]
    public void On_Should_Produce_An_Expression_Without_Invocations()
    {
        ISpecification<Customer> spec = InAmman.On((Customer c) => c.Address);

        spec.ToExpression().ToString().ShouldNotContain("Invoke");
        spec.Describe().ShouldBe("Address.City == \"Amman\"");
    }

    [Fact]
    public void On_Should_Compose_With_Other_Parent_Specifications()
    {
        ISpecification<Customer> spec = InAmman.On((Customer c) => c.Address)
            .And(Spec.Where<Customer>(c => c.Orders.Count > 0));

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Ali"]);
    }

    [Fact]
    public void ForAny_Should_Match_When_At_Least_One_Element_Satisfies()
    {
        ISpecification<Customer> spec = HighValue.ForAny((Customer c) => c.Orders);

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Ali", "Dan"]);
    }

    [Fact]
    public void ForAll_Should_Match_When_Every_Element_Satisfies()
    {
        ISpecification<Customer> spec = HighValue.ForAll((Customer c) => c.Orders);

        // Cem has no orders, which satisfies "all" vacuously.
        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Cem", "Dan"]);
    }

    [Fact]
    public void ForNone_Should_Match_When_No_Element_Satisfies()
    {
        ISpecification<Customer> spec = HighValue.ForNone((Customer c) => c.Orders);

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Bea", "Cem"]);
    }

    [Fact]
    public void Narrow_Should_Apply_A_Base_Type_Specification_To_A_Derived_Type()
    {
        ISpecification<Animal> alive = Spec.Where<Animal>(a => a.IsAlive);
        ISpecification<Dog> puppy = Spec.Where<Dog>(d => d.AgeInMonths < 12);
        Dog[] dogs =
        [
            new() { Name = "Rex", AgeInMonths = 6 },
            new() { Name = "Old", AgeInMonths = 80 },
            new() { Name = "Ghost", AgeInMonths = 3, IsAlive = false }
        ];

        ISpecification<Dog> alivePuppy = alive.Narrow<Animal, Dog>().And(puppy);

        dogs.AsQueryable().Where(alivePuppy.ToExpression()).Select(d => d.Name).ShouldBe(["Rex"]);
    }

    [Fact]
    public void Widen_Should_Only_Match_Instances_Of_The_Derived_Type()
    {
        ISpecification<Dog> puppy = Spec.Where<Dog>(d => d.AgeInMonths < 12);
        Animal[] animals =
        [
            new Dog { Name = "Rex", AgeInMonths = 6 },
            new Dog { Name = "Old", AgeInMonths = 80 },
            new Cat { Name = "Tom" }
        ];

        ISpecification<Animal> spec = puppy.Widen<Dog, Animal>();

        animals.AsQueryable().Where(spec.ToExpression()).Select(a => a.Name).ShouldBe(["Rex"]);
        spec.IsSatisfiedBy(new Cat { Name = "Tom" }).ShouldBeFalse();
    }

    [Fact]
    public void Parameterized_Bind_Should_Fix_The_Parameter_To_A_Value()
    {
        ParameterizedSpecification<Customer, Guid> ownedBy = Spec.Parameterized<Customer, Guid>((c, tenant) => c.TenantId == tenant);

        _customers.Where(ownedBy.Bind(TenantA).ToExpression()).Select(c => c.Name).ShouldBe(["Ali", "Bea"]);
        _customers.Where(ownedBy.Bind(TenantB).ToExpression()).Select(c => c.Name).ShouldBe(["Cem", "Dan"]);
    }

    [Fact]
    public void Parameterized_Bind_Should_Not_Embed_The_Value_As_A_Constant()
    {
        ISpecification<Order> spec = Spec.Parameterized<Order, decimal>((o, minimum) => o.Total >= minimum).Bind(500m);

        // A member read is what query providers turn into a parameter.
        spec.ToExpression().Body.ToString().ShouldContain(".Value");
        spec.Describe().ShouldBe("Total >= 500");
    }

    [Fact]
    public void Parameterized_Bind_With_Provider_Should_Follow_The_Current_Value()
    {
        Guid currentTenant = TenantA;
        ISpecification<Customer> spec = Spec.Parameterized<Customer, Guid>((c, tenant) => c.TenantId == tenant)
            .Bind(() => currentTenant);

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Ali", "Bea"]);
        spec.IsSatisfiedBy(_customers.First()).ShouldBeTrue();

        currentTenant = TenantB;

        _customers.Where(spec.ToExpression()).Select(c => c.Name).ShouldBe(["Cem", "Dan"]);
        spec.IsSatisfiedBy(_customers.First()).ShouldBeFalse();
    }
}
