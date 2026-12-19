---
title: "Parameterized specifications"
description: "Define a specification once with an input that you supply later, as a fixed value or as a provider that is asked each time."
sidebar_label: "Parameterized"
---

Many rules are the same every time except for one value: the current tenant, the signed-in user, a limit from configuration. `Spec.Parameterized` defines the rule once, with that value as a second lambda parameter. You bind the value when you need the specification.

```csharp
using Masterly.Specification;

public class Order
{
    public int Id { get; set; }
    public Guid TenantId { get; set; }
    public int Total { get; set; }
    public string Status { get; set; } = "";
}

ParameterizedSpecification<Order, Guid> ownedBy =
    Spec.Parameterized<Order, Guid>((order, tenantId) => order.TenantId == tenantId);

Guid northwind = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

ISpecification<Order> northwindOrders = ownedBy.Bind(northwind);

Order order = new() { TenantId = northwind, Total = 120, Status = "Paid" };
Console.WriteLine(northwindOrders.IsSatisfiedBy(order));   // True
```

`ownedBy` is a template, not a specification. Keep it in a `static readonly` field and bind it as often as you like. Each `Bind` returns a new, independent `ISpecification<T>` that you can [combine](../core/combining.md) like any other.

## Members

| Member | Purpose |
|--------|---------|
| `Spec.Parameterized<T, TParam>(expression)` | Creates the template. `new ParameterizedSpecification<T, TParam>(expression)` does the same. |
| `Bind(TParam value)` | A specification with a fixed value |
| `Bind(Func<TParam> valueProvider)` | A specification that asks the delegate for the value each time |
| `Expression` | The two-parameter expression the template was created from |

## Binding to a value that changes

Pass a delegate when the specification lives longer than the value, for example in a singleton service. The delegate is asked every time the specification is evaluated or used in a query:

```csharp
public class TenantAccessor
{
    public Guid CurrentTenantId { get; set; }
}
```

```csharp
TenantAccessor tenantAccessor = new() { CurrentTenantId = northwind };

ISpecification<Order> currentTenantOrders = ownedBy.Bind(() => tenantAccessor.CurrentTenantId);

bool forNorthwind = currentTenantOrders.IsSatisfiedBy(order);    // true

tenantAccessor.CurrentTenantId = Guid.NewGuid();
bool forAnother = currentTenantOrders.IsSatisfiedBy(order);      // false
```

In memory, the delegate is called once for each place the parameter appears in the lambda, so keep it cheap and free of side effects.

## In database queries

The value is embedded as a member read, not as a constant. Entity Framework Core therefore sends it as a query parameter, and the database can reuse its query plan for other values:

```csharp
ParameterizedSpecification<Order, int> atLeast =
    Spec.Parameterized<Order, int>((o, minimum) => o.Total >= minimum);

// db.Orders is a DbSet<Order> from your application
IQueryable<int> ids = db.Orders
    .Where(atLeast.Bind(100))
    .Select(o => o.Id);
```

```sql
DECLARE @Value int = 100;

SELECT [o].[Id]
FROM [Orders] AS [o]
WHERE [o].[Total] >= @Value
```

Compare this with a value written directly in the lambda or passed to a [property condition](properties.md), which becomes part of the SQL text.

Both forms of `Bind` translate. With a delegate, the value is read each time a query runs.

## More than one input

A template has one parameter. To pass several values, use a tuple or a small record:

```csharp
public record OrderCriteria(int Minimum, string Status);
```

```csharp
ParameterizedSpecification<Order, OrderCriteria> matching =
    Spec.Parameterized<Order, OrderCriteria>(
        (o, criteria) => o.Total >= criteria.Minimum && o.Status == criteria.Status);

ISpecification<Order> paidFrom100 = matching.Bind(new OrderCriteria(100, "Paid"));

bool matches = paidFrom100.IsSatisfiedBy(order);   // true
```

This translates as well, with one query parameter for each property.

## Parameterized or a class?

A class with a constructor parameter, as in [Defining specifications](../core/defining-specifications.md#a-specification-with-parameters), also sends its value as a query parameter.

```csharp
using System.Linq.Expressions;

public class OwnedBy(Guid tenantId) : Specification<Order>
{
    public override Expression<Func<Order, bool>> ToExpression() => o => o.TenantId == tenantId;
}

// Follows the accessor, like Bind(() => ...)
public class OwnedByCurrentTenant(TenantAccessor tenants) : Specification<Order>
{
    public override Expression<Func<Order, bool>> ToExpression() => o => o.TenantId == tenants.CurrentTenantId;
}
```

```csharp
bool byValue = new OwnedBy(northwind).IsSatisfiedBy(order);                           // true
bool byAccessor = new OwnedByCurrentTenant(tenantAccessor).IsSatisfiedBy(order);      // false, another tenant is current
```

| Prefer | When |
|--------|------|
| `Spec.Parameterized` | The rule is short, or the value should be read from a provider |
| A class | The rule deserves a name of its own in explanations, or has logic around it |

You can name a bound specification too: `ownedBy.Bind(id).Named("Owned by tenant")`.

## Edge cases and limits

- **Null arguments.** A null expression or a null delegate throws `ArgumentNullException`. A null **value** is allowed when `TParam` accepts it, and your lambda receives it.
- **Mutable values.** `Bind(value)` keeps a reference. If you bind a list and change the list later, the specification sees the change. Bind a copy to avoid that.
- **Display.** `Describe()` and the other explaining features show the current value, as in `Total >= 100`.
- **Frozen copies.** [`Cached()`](../core/performance.md) freezes the structure of the expression, not the bound value. A specification bound to a delegate still follows its provider.

## See also

- [Conditional rules](conditional.md): switch a rule on and off at run time
- [Defining specifications](../core/defining-specifications.md)
- [Entity Framework Core](../querying/entity-framework-core.md)
