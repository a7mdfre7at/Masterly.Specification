---
title: "Overview"
description: "What a specification is, what the library adds to the pattern, and where to find each feature."
---

A specification is a business rule written as an object. "The customer is active" becomes one named, tested thing that the rest of the code refers to, instead of a lambda copied into every query.

```csharp
using Masterly.Specification;

ISpecification<Customer> isActive = Spec.Where<Customer>(c => c.IsActive);
ISpecification<Customer> isPremium = Spec.Where<Customer>(c => c.IsPremium);

ISpecification<Customer> canPreorder = isActive & isPremium;

bool allowed = canPreorder.IsSatisfiedBy(customer);            // one object, in memory
List<Customer> all = db.Customers.Where(canPreorder).ToList(); // many rows, as SQL
```

That is the inline style. The other style is a class that derives from `Specification<T>`, which gives each condition a name and a file of its own:

```csharp
using System.Linq.Expressions;

public class ActiveCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsActive;
}

public class PremiumCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsPremium;
}
```

```csharp
ISpecification<Customer> canPreorderToo = new ActiveCustomer() & new PremiumCustomer();

bool same = canPreorderToo.IsEquivalentTo(canPreorder);   // true
```

Both styles give you an `ISpecification<T>`, so every feature works with either and you can mix them freely. [Defining specifications](../core/defining-specifications.md#class-or-fluent) helps you choose.

> **Note:** A `Specification<T>` is one yes-or-no condition. To put a whole query in a class, with its includes, ordering and paging, derive from `QuerySpecification<T>` instead. See [Query specifications](../querying/query-specifications.md#two-ways-to-write-one), or [Coming from Ardalis.Specification](../querying/from-ardalis.md) if you know that library, where `Specification<T>` is the whole query.

Masterly.Specification keeps every rule as a LINQ expression tree. Combining rules gives one ordinary lambda with nothing hidden inside it, which is why Entity Framework Core and other providers can translate the result. It is also why the library can read a rule back: explain it, compare it, simplify it, or tell you what an object would have to change to satisfy it.

> **Note:** `&`, `|`, `^` and `!` on variables typed as `ISpecification<T>` need C# 14 or later in your project. Every operator also exists as a method, such as `isActive.And(isPremium)`, which works in any version.

## What you can do

### Write and combine rules

| Task | Page |
|---|---|
| Write a rule as a class or from a lambda | [Defining specifications](../core/defining-specifications.md) |
| Check an object, or get the expression | [Evaluating](../core/evaluating.md) |
| Combine rules with and, or, not, xor, implies and more | [Combining](../core/combining.md) |
| Require all, any, none, at least or exactly n of several rules | [Counting](../core/counting.md) |
| Build a rule step by step | [Builder](../core/builder.md) |
| Compare properties, text, numbers and collections | [Properties](../conditions/properties.md) |
| Compare dates, with a clock you can replace in tests | [Dates and times](../conditions/dates-and-times.md) |
| Apply a rule only when a condition holds | [Conditional rules](../conditions/conditional.md) |
| Apply a customer rule to an order, or to any item in a list | [Related objects](../conditions/related-objects.md) |
| Give a rule an input, such as the current tenant | [Parameterized](../conditions/parameterized.md) |

### Ask about a rule

| Question | Page |
|---|---|
| Why did this object pass or fail? | [Tracing](../explaining/tracing.md) |
| What would have to change for it to pass? | [Counterfactuals](../explaining/counterfactuals.md) |
| What was the answer last month, and when will it change? | [Time travel](../explaining/time-travel.md) |
| Can this rule ever be true? Do these two rules mean the same? | [Logic analysis](../explaining/logic-analysis.md) |
| How do I show this rule to somebody who does not read code? | [Describing](../explaining/describing.md) |

### Put rules to work

| Task | Page |
|---|---|
| Report every violated rule with a code, message and severity | [Policies](../rules/policies.md) |
| Score and rank objects by weighted criteria | [Scorecards](../rules/scorecards.md) |
| Await a check, such as a call to another service | [Async](../rules/async.md) |
| Let users write filters as text or JSON | [Text filters](../dynamic/text-filters.md), [JSON rules](../dynamic/json-rules.md) |
| Describe a whole query: filter, search, includes, order, paging, projection | [Query specifications](../querying/query-specifications.md) |
| Run queries through repositories | [Repositories](../querying/repositories.md) |
| Use all of it with Entity Framework Core | [Entity Framework Core](../querying/entity-framework-core.md) |

## Memory or database

Most specifications work in both places. A few exist only in memory, because a database cannot run them:

- [Async specifications](../rules/async.md) have no expression form.
- A conditional rule built with `When(...).Otherwise(...)` carries a compiled delegate. See [Conditional rules](../conditions/conditional.md).
- Anything that calls your own .NET methods works in memory, but a query provider will refuse it. See [Troubleshooting](../guides/troubleshooting.md).

## When to use specifications

Use them when:

- the same condition appears in more than one place,
- a rule has a name in the language of your business,
- you combine conditions at run time,
- you need to test a rule, or explain its result, on its own.

Skip them for a condition that is used once and reads clearly inline. A specification also describes *which* objects match; it is not the place for joins, grouping or reporting queries.

## Next

[Install the packages](./installation.md), then follow the [quick start](./quick-start.md).
