---
title: "Quick start"
description: "Define a specification, combine it with another, use it in memory and in an Entity Framework Core query, and ask it why an object failed."
---

On this page you write two rules about a customer, combine them, use the result both on an object and in a database query, put the whole query in a class, and then ask the rule to explain itself.

## 1. Install the package

```bash
dotnet add package Masterly.Specification
```

See [Installation](installation.md) for supported .NET versions and the Entity Framework Core package.

## 2. Define a rule

A specification is a class that derives from `Specification<T>` and returns a lambda expression.

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public bool IsActive { get; set; }
}

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}
```

For a rule you use in one place, `Spec.Where` does the same without a class:

```csharp
ISpecification<Customer> premium = Spec.Where<Customer>(c => c.Balance >= 10000);
```

## 3. Check an object

```csharp
Customer sara = new() { Name = "Sara", Age = 16, Balance = 2500, IsActive = true };

bool isAdult = new AdultCustomer().IsSatisfiedBy(sara);   // false
```

## 4. Combine rules

`And`, `Or` and `Not` return new specifications. `Named` gives an inline rule a name that appears in explanations; a class is named after its type.

```csharp
ISpecification<Customer> goldMember = new AdultCustomer()
    .And(premium.Named("Premium"))
    .And(Spec.Where<Customer>(c => c.IsActive));

bool isGold = goldMember.IsSatisfiedBy(sara);   // false
```

If the combination matters to your business, give it a class of its own. `AllSpecification<T>` takes any number of parts:

```csharp
public class PremiumCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= 10000;
}

public class ActiveCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsActive;
}

public class GoldMember() : AllSpecification<Customer>(
    new AdultCustomer(), new PremiumCustomer(), new ActiveCustomer());
```

```csharp
bool isGoldMember = new GoldMember().IsSatisfiedBy(sara);   // false
```

`new GoldMember()` and `goldMember` are interchangeable in the steps below.

You can also filter a list. `Where` accepts a specification directly:

```csharp
List<Customer> customers =
[
    sara,
    new() { Name = "Omar", Age = 41, Balance = 18000, IsActive = true },
    new() { Name = "Lina", Age = 29, Balance = 12000, IsActive = false }
];

List<Customer> goldMembers = customers.Where(goldMember).ToList();

Console.WriteLine(string.Join(", ", goldMembers.Select(c => c.Name)));   // "Omar"
```

## 5. Use the same rule in a query

A specification is an expression, so Entity Framework Core can translate it. Assume your application has this context:

```csharp
using Microsoft.EntityFrameworkCore;

public class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
}
```

The rule from step 4 works on the `DbSet` without changes:

```csharp
// db is a ShopContext from your application
List<Customer> fromDatabase = await db.Customers
    .Where(goldMember)
    .ToListAsync();
```

With SQL Server, the query is:

```sql
SELECT [c].[Id], [c].[Age], [c].[Balance], [c].[IsActive], [c].[Name]
FROM [Customers] AS [c]
WHERE [c].[Age] >= 18 AND [c].[Balance] >= 10000.0 AND [c].[IsActive] = CAST(1 AS bit)
```

## 6. Put the whole query in a class

A `Specification<T>` is one condition: an object satisfies it or not. To keep the ordering, paging and includes together with the filter, derive from `QuerySpecification<T>` and describe the query in the constructor:

```csharp
public class GoldMembersByName : QuerySpecification<Customer>
{
    public GoldMembersByName(int page)
    {
        Where(new GoldMember());
        OrderBy(c => c.Name);
        Page(page, 20);
    }
}
```

The class runs on a list as it is:

```csharp
List<Customer> firstPage = new GoldMembersByName(page: 1).Evaluate(customers).ToList();   // Omar
```

With the `Masterly.Specification.EntityFrameworkCore` package it runs on a `DbSet` too:

```csharp
using Masterly.Specification.EntityFrameworkCore;
```

```csharp
List<Customer> firstPageFromDatabase = await db.Customers.ToListAsync(new GoldMembersByName(page: 1));
```

[Query specifications](../querying/query-specifications.md) lists everything such a class can contain. If you know Ardalis.Specification, this is the counterpart of its `Specification<T>`; see [Coming from Ardalis.Specification](../querying/from-ardalis.md).

## 7. Ask why it failed

`Trace` evaluates the rule and records every condition. `GetFailureReasons` lists the ones that caused the failure.

```csharp
SpecificationTrace trace = goldMember.Trace(sara);

foreach (string reason in trace.GetFailureReasons())
{
    Console.WriteLine(reason);
}
```

```text
AdultCustomer: Age >= 18 was not satisfied (Age = 16)
Premium: Balance >= 10000 was not satisfied (Balance = 2500)
```

`HowToSatisfy` goes one step further and finds the smallest change that would make the object pass:

```csharp
Console.WriteLine(goldMember.HowToSatisfy(sara));
```

```text
- Age: 16 -> 18, Balance: 2500 -> 10000
```

## See also

- [Defining specifications](../core/defining-specifications.md): classes, inline rules and rules with parameters
- [Combining specifications](../core/combining.md): every logical operator
- [Tracing](../explaining/tracing.md) and [Counterfactuals](../explaining/counterfactuals.md): the features from step 7
- [Query specifications](../querying/query-specifications.md): whole queries, as in step 6
- [Entity Framework Core](../querying/entity-framework-core.md): includes, paging and repositories
