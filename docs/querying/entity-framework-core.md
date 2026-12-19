---
title: "Entity Framework Core"
description: "Run query specifications against a DbSet, with LIKE searches, includes, tracking options, paging and single-statement deletes."
---

Any specification can filter a `DbSet`, because it is an expression. The `Masterly.Specification.EntityFrameworkCore` package adds what a whole [query specification](./query-specifications.md) needs: `LIKE` searches, includes, tracking, split queries, query filters and tags, and asynchronous methods that run it.

```bash
dotnet add package Masterly.Specification.EntityFrameworkCore
```

```csharp
using System.Collections.Generic;
using System.Threading.Tasks;
using Masterly.Specification;
using Masterly.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

public class ActiveCustomers : QuerySpecification<Customer>
{
    public ActiveCustomers(string? search, int page)
    {
        Where(c => c.IsActive);
        SearchFor(search, c => c.Name, c => c.Email);
        OrderBy(c => c.Name);
        Page(page, 20);
        AsNoTracking();
        TagWith("Active customers");
    }
}

public class CustomerQueries(ShopContext db)
{
    public Task<List<Customer>> Find(string? search) =>
        db.Customers.ToListAsync(new ActiveCustomers(search, page: 1));
}
```

`ShopContext` is an ordinary `DbContext`. Here is the part of the SQL that the specification decides, for the search text `example` on SQLite with Entity Framework Core 10:

```sql
-- Active customers

FROM "Customers" AS "c"
WHERE "c"."IsActive" AND ("c"."Name" LIKE @Value ESCAPE '\' OR "c"."Email" LIKE @Value1 ESCAPE '\')
ORDER BY "c"."Name"
LIMIT @p3 OFFSET @p
```

Values reach the database as parameters. A search sets its escape character explicitly, so a pattern means the same on every database.

## The methods

They are extension methods on `IQueryable<T>` for entity types, so they work on a `DbSet` and on any query you have already started.

| Method | What it does |
|---|---|
| `WithSpecification(query)` | Returns the query without running it. Compose it further, or run it yourself. |
| `ToListAsync(query)` | Runs it and returns the results |
| `ToPagedResultAsync(query)` | Runs it and a count, and returns a [`PagedResult`](./paging.md) |
| `CountAsync(query)` | Counts the matches. Ordering, paging and includes are left out. |
| `AnyAsync(query)` | Whether anything matches |
| `ExecuteDeleteAsync(query)` | Deletes every match with one statement, and returns how many |

```csharp
ActiveCustomers specification = new(search: null, page: 1);

IQueryable<Customer> query = db.Customers.WithSpecification(specification);
List<Customer> customers = await db.Customers.ToListAsync(specification);
PagedResult<Customer> page = await db.Customers.ToPagedResultAsync(specification);
int count = await db.Customers.CountAsync(specification);
bool any = await db.Customers.AnyAsync(specification);
```

- `WithSpecification`, `ToListAsync` and `ToPagedResultAsync` also take a projected specification, and then return `TResult`.
- Every method has an optional `evaluator` parameter. `SpecificationEvaluator.Default` is used when you leave it out. See [Extending evaluation](./extending-evaluation.md).
- The methods that run a query also take a `CancellationToken`, before the evaluator.

### With a plain specification

`WithSpecification` also accepts an `ISpecification<T>`, which does the same as [`Where`](./linq.md). Continue with Entity Framework's own methods:

```csharp
ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18);

List<Customer> adults = await db.Customers.WithSpecification(adult).ToListAsync();
```

A specification class works the same way, and takes its inputs in the constructor:

```csharp
using System.Linq.Expressions;

public class CustomerOfAge(int minimum) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= minimum;
}
```

```csharp
List<Customer> adultsToo = await db.Customers.WithSpecification(new CustomerOfAge(18)).ToListAsync();
```

## What becomes what

| Query specification | Entity Framework Core |
|---|---|
| `Where` | `Where` |
| `Search`, `SearchFor` | `EF.Functions.Like` with an escape character |
| `Include`, `ThenInclude`, filtered and text includes | `Include`, `ThenInclude` |
| `OrderBy`, `ThenBy` and the descending forms | The same, with a null test before a key that [can be null](./paging.md#null-sort-keys) |
| `Skip`, `Take`, `Page`, `SeekAfter` | `Skip`, `Take` and a `Where` on the key |
| `Select`, `SelectMany` | The same. Only the selected columns are read. |
| `AsNoTracking`, `AsNoTrackingWithIdentityResolution`, `AsTracking` | The same. Without one, the context's default applies. |
| `AsSplitQuery` | The same |
| `IgnoreQueryFilters` | The same, also for counts and deletes |
| `IgnoreAutoIncludes` | The same |
| `TagWith` | The same. Each tag is a comment above the command. |
| `PostProcess`, `PostProcessResults` | Run in memory over the loaded results |
| `WithCacheKey`, `EnableCache`, `CacheFor` | Nothing. They are for your own caching code. |

## Includes and split queries

```csharp
QuerySpecification<Customer> query = Spec.Query<Customer>()
    .Include(c => c.Orders).ThenInclude(o => o.Items)
    .OrderBy(c => c.Id)
    .AsSplitQuery();

List<Customer> customers = await db.Customers.ToListAsync(query);
```

With `AsSplitQuery` this sends one command for the customers, one for the orders and one for the items. Without it, all three tables are joined in one command. When you combine a split query with paging, make the order unique, because each command pages on its own.

## Projections

```csharp
QuerySpecification<Customer, string> names = Spec.Query<Customer>()
    .Where(c => c.IsActive)
    .OrderBy(c => c.Name)
    .Select(c => c.Name);

List<string> result = await db.Customers.ToListAsync(names);
```

```sql
SELECT "c"."Name"
FROM "Customers" AS "c"
WHERE "c"."IsActive"
ORDER BY "c"."Name"
```

With `SelectMany`, paging and the total count apply to the flattened rows:

```csharp
QuerySpecification<Customer, Order> orders = Spec.Query<Customer>()
    .Where(c => c.IsActive)
    .OrderBy(c => c.Name)
    .SelectMany(c => c.Orders)
    .Take(2);

List<Order> firstTwo = await db.Customers.ToListAsync(orders);
```

```sql
SELECT "o"."Id", "o"."CustomerId", "o"."PlacedAt", "o"."Status", "o"."Total"
FROM "Customers" AS "c"
INNER JOIN "Orders" AS "o" ON "c"."Id" = "o"."CustomerId"
WHERE "c"."IsActive"
ORDER BY "c"."Name"
LIMIT @p
```

## Deleting without loading

```csharp
int deleted = await db.Orders.ExecuteDeleteAsync(Spec.Query<Order>().Where(o => o.Total < 50));
```

```sql
DELETE FROM "Orders" AS "o"
WHERE "o"."Total" < 50.0
```

The command runs at once and bypasses the change tracker, so entities that are already loaded are not updated. Ordering and paging are ignored: a `Take(10)` does not limit the delete. It needs a relational provider.

## Repositories

`AddRepositories` registers `IRepository<T>` and `IReadRepository<T>` for every entity type of a context:

```csharp
services.AddRepositories<ShopContext>();
```

For Blazor Server and background services, `AddContextFactoryRepositories` registers repositories that [create a context per operation](./repositories.md#a-context-per-operation).

To change how a repository behaves, derive from `RepositoryBase<T>` or `ContextFactoryRepositoryBase<T, TContext>`. [Repositories](./repositories.md#with-entity-framework-core) covers both, including how `UpdateAsync` treats detached entities.

## Providers that are not relational

`UseInMemoryDatabase` treats the pattern of `EF.Functions.Like` as a regular expression, so a search for `B.b` finds `Bob`. The repository base classes handle this themselves: on a provider that is not relational they replace the `LIKE` step with the in-memory one.

When you call `WithSpecification`, `ToListAsync` and the others directly on such a context, pass an evaluator that does the same:

```csharp
QueryEvaluator evaluator = SpecificationEvaluator.Default.Replace<LikeSearchStep>(SearchStep.Instance);

List<Customer> found = await db.Customers.ToListAsync(
    Spec.Query<Customer>().SearchFor("100%", c => c.Name), evaluator: evaluator);
```

Do not use that evaluator on a relational database, which cannot translate the in-memory match.

## Versions

| Target framework | Entity Framework Core |
|---|---|
| .NET 8 | 8 |
| .NET 10 | 10 |
| .NET 11 | 11 |

The results are the same on all three, apart from a few [sort keys with missing values on version 8](./paging.md#entity-framework-core-8). The generated SQL differs in details such as parameter names.

## Edge cases and limits

- **Use `WithSpecification`, not `Apply`.** `Apply` from the core package knows the standard LINQ operators only. It leaves out includes and options, and a search through it cannot be translated.
- **What translates.** A condition must be something your provider can translate. The features of the library say on their own pages whether they do. Conditions that run your own code, such as `When(...)` with a delegate, cannot.
- **`WithSpecification` does not post-process.** It only builds the query. `ToListAsync` and `ToPagedResultAsync` run the `PostProcess` function.
- **Entity types only.** Tracking, includes and filters apply to entity types. Asking for them on a query over a value type throws `InvalidOperationException`.
- **Case in searches** follows the collation of the database. See [Query specifications](./query-specifications.md#edge-cases-and-limits).

## See also

- [Query specifications](./query-specifications.md)
- [Paging](./paging.md)
- [Extending evaluation](./extending-evaluation.md)
- [API reference: Entity Framework Core](../reference/api-entity-framework.md)
