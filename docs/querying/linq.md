---
title: "LINQ Integration"
description: "Pass a specification straight to Where, WhereNot, Any, All, Count and Partition, on database queries and on in-memory collections."
---

A specification is most often used to filter something. The library adds LINQ operators that take a specification directly, so you do not have to call `ToExpression()` or `IsSatisfiedBy` yourself. They work on `IQueryable<T>`, where the database does the work, and on `IEnumerable<T>`, where the check runs in memory.

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Masterly.Specification;

List<Customer> customers =
[
    new("Alice", 150000, true),
    new("Bob", 200, true),
    new("Carol", 120000, false)
];

ISpecification<Customer> rich = Spec.Where<Customer>(c => c.Balance >= 100000);

foreach (Customer customer in customers.Where(rich))
    Console.WriteLine(customer.Name);

Console.WriteLine(customers.Count(rich));

public record Customer(string Name, decimal Balance, bool IsActive);
```

```text
Alice
Carol
2
```

A specification class goes in the same place:

```csharp
using System.Linq.Expressions;

public class RichCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= 100000;
}
```

```csharp
Console.WriteLine(customers.Count(new RichCustomer()));   // 2
Console.WriteLine(customers.Where(new RichCustomer()).First().Name);   // Alice
```

The operators are extension methods in the namespace `Masterly.Specification`, so one `using` brings them in next to the ones of `System.Linq`.

## The operators

| Operator | Result | `IQueryable<T>` | `IEnumerable<T>` |
|---|---|---|---|
| `Where(spec)` | The elements that satisfy the specification | yes | yes |
| `WhereNot(spec)` | The elements that do not satisfy it | yes | yes |
| `Any(spec)` | Whether at least one element satisfies it | yes | yes |
| `All(spec)` | Whether every element satisfies it | yes | yes |
| `Count(spec)` | How many elements satisfy it | yes | yes |
| `Partition(spec)` | Both groups, as `(Satisfied, Unsatisfied)` | no | yes |

Each of them accepts a variable typed as `ISpecification<T>` as well as a class that derives from `Specification<T>`. A null source or a null specification throws `ArgumentNullException`.

## Database queries

On an `IQueryable<T>` the operator hands the specification's expression to the query provider. Nothing is loaded to run the filter. `db` is an Entity Framework Core context:

```csharp
ISpecification<Customer> rich = Spec.Where<Customer>(c => c.Balance >= 100000);

IQueryable<Customer> query = db.Customers.Where(rich);
IQueryable<Customer> others = db.Customers.WhereNot(rich);
int count = db.Customers.Count(rich);
bool any = db.Customers.Any(rich);
bool all = db.Customers.All(rich);
```

With SQLite, `count` and `all` run these commands:

```sql
SELECT COUNT(*)
FROM "Customers" AS "c"
WHERE "c"."Balance" >= 100000.0

SELECT NOT EXISTS (
    SELECT 1
    FROM "Customers" AS "c"
    WHERE "c"."Balance" < 100000.0)
```

`Any`, `All` and `Count` run synchronously. For the asynchronous versions, filter first and continue with the provider's own methods, for example `await db.Customers.Where(rich).CountAsync()`. The package for [Entity Framework Core](./entity-framework-core.md) adds methods for whole queries.

`Where` returns an ordinary query, so it can be mixed with any other LINQ operator:

```csharp
ISpecification<Customer> rich = Spec.Where<Customer>(c => c.Balance >= 100000);

List<string> names = db.Customers
    .Where(rich)
    .OrderBy(c => c.Name)
    .Select(c => c.Name)
    .ToList();
```

## In-memory collections

On an `IEnumerable<T>` each element goes through `IsSatisfiedBy`. Wrappers such as `Memoized()` and `Instrumented()` therefore take part, which they cannot do in a database query:

```csharp
InstrumentedSpecification<Customer> active = Spec.Where<Customer>(c => c.IsActive).Instrumented();

int count = customers.Count(active);
long evaluations = active.Statistics.Evaluations; // one for each customer
```

`Where` and `WhereNot` are lazy, like their `System.Linq` counterparts. `Partition` is not: it reads the sequence once and returns two lists that keep the original order.

```csharp
ISpecification<Customer> rich = Spec.Where<Customer>(c => c.Balance >= 100000);

(IReadOnlyList<Customer> satisfied, IReadOnlyList<Customer> unsatisfied) = customers.Partition(rich);
```

See [Performance](../core/performance.md) for the wrappers.

## Contains and SequenceEqual on arrays

From C# 14, `array.Contains(x)` inside a lambda compiles to a call over a span. The expression interpreter cannot run that call, and Entity Framework Core 8 cannot translate it. The library rewrites it to `Enumerable.Contains`, so you can write the natural code:

```csharp
string[] names = ["Alice", "Eve"];

List<Customer> selected = db.Customers
    .Where(Spec.Where<Customer>(c => names.Contains(c.Name)))
    .ToList();
```

```sql
WHERE "c"."Name" IN (@names1, @names2)
```

The rewrite covers:

- `Contains` and `SequenceEqual`, with and without a comparer, including the overload that C# picks for arrays of enums and of nullable values on .NET 10 and later.
- Every place where the library hands an expression to a provider: `Spec.Where(...).ToExpression()`, the criteria of a [query specification](./query-specifications.md), and the queryable operators on this page.

So `d.Hash.SequenceEqual(bytes)` and `subquery.ToArray().Contains(x)` translate on Entity Framework Core 8, 10 and 11.

## Edge cases and limits

### Null arrays and strings

In-memory evaluation treats a null array or string as empty, as the span form does. `Contains` gives false, and `SequenceEqual` compares it as an empty sequence. It makes no difference whether the array comes from the entity or is a captured variable, or whether you wrote `Enumerable.Contains` yourself.

| Evaluated with | A null array |
|---|---|
| `IsSatisfiedBy`, composed specifications included | is empty |
| `Cached()` | is empty |
| `Trace` and `Evaluate` | is empty |
| `Timeline`, `NextChange`, `UpcomingChanges` | is empty |
| `HowToSatisfy`, `HowToViolate`, `NearMisses`, `HowToComply` | is empty |
| `list.AsQueryable().Where(spec.ToExpression())` | throws `ArgumentNullException` |
| `Compile()` | throws `ArgumentNullException` |

The last two run the plain `Enumerable` call, which does not accept null.

`Trace` and the what-if searches also evaluate other span methods on an array correctly, such as `IndexOf` and `ContainsAny`. A query provider may not translate those.

### Very large specifications

Specifications built by code can have thousands of terms. They work, without using thread-pool threads:

- **In-memory evaluation, structural equality, `Evaluate` and `Explain`** handle very deep compositions, including `Exactly`, `AtLeast` and `AtMost` nested thousands of levels deep.
- **The tree-based features** handle any depth and shape: `Trace`, `Describe`, `ToTree`, `ToTreeString`, `ToMermaid`, `Analyze`, `IsEquivalentTo`, `Entails`, `IsMutuallyExclusiveWith` and `Simplify`.
- **The readers of a trace** do too: `GetCauses`, `GetFailureReasons`, `ToString`, `ToMermaid`, and so `EnsureSatisfiedBy`.
- **`HasErrors`, `DescendantsAndSelf()` and `Leaves()`** are safe at any depth. The last two enumerate lazily, parents first and children from left to right.

"Any shape" covers:

- chains built with `And` / `Or` or with `&` and `|`, left-nested, right-nested or alternating, as the fluent builder produces them;
- chains that pass through `Named`, `Cached`, `Not`, `AndNot` or your own subclass of a library operator;
- a single long expression that mixes `&&`, `||` and `!` hundreds of levels deep;
- flat chains such as `AnyOf` over many specifications, tested with 20,000 terms;
- one condition with thousands of operands, tested with 20,000 operands joined with `|` on a 512 KB thread.

What it costs:

| Operation | Cost |
|---|---|
| Writing the text of a long condition (a `\|`, `&`, `^` or arithmetic chain, or an `&&` / `\|\|` chain) | Time and memory in proportion to its length |
| `Evaluate` and `Explain` of a long left-nested condition | Time and memory in proportion to its length |
| `Evaluate`, `Explain` and `Describe` of a deep tree | Memory in proportion to their text |
| A trace's `ToString()`, a specification's `ToTreeString()` | About twice the size of the text |
| Building the expression of nested `Exactly` / `AtLeast` / `AtMost` | Quadratic in the nesting depth: about 3 s at 3,000 levels and about 30 s at 10,000 |

Only `&&` and `||` are split into separate conditions. A long chain of `|`, `&`, `^` or arithmetic is reported as one condition, and can still be printed.

When a deep tree needs more stack, the work continues on a thread of the library's own while the caller waits. The output is the same, and it is safe when the thread pool is exhausted or capped. The same applies to a deep subexpression that `Explain`, `Evaluate` or `Describe` prints whole, such as the invocation of a nested predicate, an array initializer, a type test or an object initializer.

The exceptions run entirely on the calling thread: `ToString()` and `ToMermaid()` of a trace, and `ToMermaid()` and `ToTreeString()` of a specification. The `ToString()` of your own traced values may therefore use locks or thread-local state that the caller holds.

## See also

- [Query specifications](./query-specifications.md): filter, search, ordering, paging and projection in one object
- [Entity Framework Core](./entity-framework-core.md)
- [Related objects](../conditions/related-objects.md): conditions on navigations and collections
- [Defining specifications](../core/defining-specifications.md)
