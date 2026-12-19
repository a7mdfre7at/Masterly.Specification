---
title: "Related objects and collections"
description: "Apply a specification written for one type to a parent object, to the items of a collection, or along an inheritance chain."
sidebar_label: "Related objects"
---

You have a rule for `Address` and want to filter customers by their address. Or a rule for `Order`, and you want customers with at least one such order. Instead of writing the rule again for `Customer`, re-target the one you have.

```csharp
using Masterly.Specification;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public Address? Address { get; set; }
    public List<Order> Orders { get; set; } = [];
}

public class Address
{
    public int Id { get; set; }
    public string City { get; set; } = "";
    public string Country { get; set; } = "";
}

public class Order
{
    public int Id { get; set; }
    public int Total { get; set; }
    public string Status { get; set; } = "";
}

ISpecification<Address> inAmman = Spec.Where<Address>(a => a.City == "Amman");

ISpecification<Customer> customerInAmman = inAmman.On((Customer c) => c.Address!);

Customer sara = new()
{
    Name = "Sara",
    Address = new() { City = "Amman", Country = "JO" },
    Orders = [new() { Total = 750, Status = "Paid" }, new() { Total = 40, Status = "Open" }]
};

Console.WriteLine(customerInAmman.IsSatisfiedBy(sara));   // True
Console.WriteLine(customerInAmman.Describe());
```

```text
Address.City == "Amman"
```

The result is one plain expression, as if you had written `c => c.Address.City == "Amman"`. It works in memory and translates to SQL when the inner rule does.

With classes, write one specification for the related type and re-target it inside another:

```csharp
using System.Linq.Expressions;

public class AddressInCity(string city) : Specification<Address>
{
    public override Expression<Func<Address, bool>> ToExpression() => a => a.City == city;
}

public class HighValueOrder : Specification<Order>
{
    public override Expression<Func<Order, bool>> ToExpression() => o => o.Total > 500;
}

public class CustomerInCity(string city) : Specification<Customer>
{
    private readonly ISpecification<Customer> _rule = new AddressInCity(city).On((Customer c) => c.Address!);

    public override Expression<Func<Customer, bool>> ToExpression() => _rule.ToExpression();
}

public class HighValueCustomer : Specification<Customer>
{
    private readonly ISpecification<Customer> _rule = new HighValueOrder().ForAny((Customer c) => c.Orders);

    public override Expression<Func<Customer, bool>> ToExpression() => _rule.ToExpression();
}
```

```csharp
ISpecification<Customer> bigSpenderInAmman = new CustomerInCity("Amman").And(new HighValueCustomer());

Console.WriteLine(bigSpenderInAmman.IsSatisfiedBy(sara));   // True
```

## The methods

| Method | From | To | Satisfied when |
|--------|------|----|----------------|
| `On(selector)` | `T` | a parent with a `T` | the selected object satisfies the rule |
| `ForAny(collection)` | `T` | a parent with a collection of `T` | at least one item satisfies the rule |
| `ForAll(collection)` | `T` | a parent with a collection of `T` | every item satisfies the rule, or there are no items |
| `ForNone(collection)` | `T` | a parent with a collection of `T` | no item satisfies the rule |
| `Narrow<TBase, TDerived>()` | a base type | a derived type | the rule for the base type is satisfied |
| `Widen<TDerived, TBase>()` | a derived type | a base type | the object is a `TDerived` and satisfies the rule |

Write the parameter type in the lambda, as in `(Customer c) => c.Orders`. The compiler uses it to work out the parent type. You can also name both types: `inAmman.On<Customer, Address>(c => c.Address!)`.

## Collections

```csharp
ISpecification<Order> highValue = Spec.Where<Order>(o => o.Total > 500);

ISpecification<Customer> hasHighValueOrder = highValue.ForAny((Customer c) => c.Orders);
ISpecification<Customer> onlyHighValueOrders = highValue.ForAll((Customer c) => c.Orders);
ISpecification<Customer> noHighValueOrders = highValue.ForNone((Customer c) => c.Orders);

bool any = hasHighValueOrder.IsSatisfiedBy(sara);      // true
bool all = onlyHighValueOrders.IsSatisfiedBy(sara);    // false
bool none = noHighValueOrders.IsSatisfiedBy(sara);     // false
```

An empty collection satisfies `ForAll`. To require at least one item as well, combine it with `ForAny`:

```csharp
ISpecification<Customer> hasOrdersAndAllAreHigh = onlyHighValueOrders.And(hasHighValueOrder);
```

The rule for the item can be a combination of its own. Both conditions below apply to the same order:

```csharp
ISpecification<Order> paid = Spec.Where<Order>(o => o.Status == "Paid");

ISpecification<Customer> paidHighValue = highValue.And(paid).ForAny((Customer c) => c.Orders);

// db.Customers is a DbSet<Customer> from your application
IQueryable<string> names = db.Customers
    .Where(paidHighValue.And(customerInAmman))
    .Select(c => c.Name);
```

```sql
SELECT [c].[Name]
FROM [Customers] AS [c]
LEFT JOIN [Addresses] AS [a] ON [c].[AddressId] = [a].[Id]
WHERE EXISTS (
    SELECT 1
    FROM [Orders] AS [o]
    WHERE [c].[Id] = [o].[CustomerId] AND [o].[Total] > 500 AND [o].[Status] = N'Paid') AND [a].[City] = N'Amman'
```

This is different from `highValue.ForAny(...).And(paid.ForAny(...))`, where one order can be high in value and another one paid.

To count related items ("at least three orders"), use `HasMinCount` and its relatives from [Property conditions](properties.md#collections).

## Parents and children of the same type

A rule can be combined with itself on a collection of the same type:

```csharp
public class Employee
{
    public int Id { get; set; }
    public bool IsSenior { get; set; }
    public List<Employee> Reports { get; set; } = [];
}
```

```csharp
ISpecification<Employee> senior = Spec.Where<Employee>(e => e.IsSenior);

ISpecification<Employee> seniorLeadingSeniors = senior.And(senior.ForAny((Employee e) => e.Reports));
```

This translates to SQL too. You can also reuse one selector lambda for both the collection and a rule on its items. The library gives the outer lambda a new parameter when the two would clash.

## Base and derived types

A rule for a base type does not fit a specification for a derived type on its own, because `ISpecification<T>` is invariant. `Narrow` converts it:

```csharp
public class Animal
{
    public int Id { get; set; }
    public bool IsAlive { get; set; }
}

public class Dog : Animal
{
    public int AgeInMonths { get; set; }
}
```

```csharp
ISpecification<Animal> alive = Spec.Where<Animal>(a => a.IsAlive);
ISpecification<Dog> puppy = Spec.Where<Dog>(d => d.AgeInMonths < 12);

ISpecification<Dog> alivePuppy = alive.Narrow<Animal, Dog>().And(puppy);

bool isAlivePuppy = alivePuppy.IsSatisfiedBy(new Dog { IsAlive = true, AgeInMonths = 4 });   // true
```

`Widen` goes the other way. The result is satisfied only by objects that are a `Dog` and a puppy:

```csharp
ISpecification<Animal> anyPuppy = puppy.Widen<Dog, Animal>();

bool otherAnimal = anyPuppy.IsSatisfiedBy(new Animal());              // false
bool youngDog = anyPuppy.IsSatisfiedBy(new Dog { AgeInMonths = 4 });  // true
```

In Entity Framework Core, both translate for types that are mapped as an inheritance hierarchy. `Widen` becomes a check on the discriminator.

## Edge cases and limits

- **The result follows the inner rule.** The expression is built again on each evaluation, so an inner rule that changes over time, such as `OnlyWhen(() => ...)`, is always read as it is now. For hot loops, wrap the result in [`Cached()`](../core/performance.md).
- **A null related object** throws `NullReferenceException` in memory when the rule reads a member of it. In SQL the row does not match. Add a null check for in-memory use:

  ```csharp
  ISpecification<Customer> safe = Spec.Where<Customer>(c => c.Address != null).And(customerInAmman);

  bool withoutAddress = safe.IsSatisfiedBy(new Customer());   // false
  ```

- **A null collection** throws `ArgumentNullException` in memory.
- **Related data must be loaded** for in-memory checks. With Entity Framework Core, a navigation that was not included is null or empty, so `ForNone` and `ForAll` pass although the database has matching rows. In a query this is not a concern.
- **Null arguments** throw `ArgumentNullException`.
- **The returned type** is `ISpecification<T>`. It is not an `ExpressionSpecification<T>`, so do not cast it to one.

## See also

- [Property conditions](properties.md): conditions on a single property or collection
- [Combining](../core/combining.md)
- [Entity Framework Core](../querying/entity-framework-core.md): loading related data with includes
