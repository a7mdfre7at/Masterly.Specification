---
title: "Extending Evaluation"
description: "Add your own step to the query evaluator, replace a built-in one, or read a query specification from your own code."
---

A query specification only describes a query. A `QueryEvaluator` turns it into one by running a list of small steps: filter, search, order, page. When your application needs something the library does not have, such as a tenant filter or a query hint, you add a step instead of writing an evaluator of your own.

This example adds `ForTenant(id)`. A builder method stores the tenant in `Items`, and a step reads it back:

```csharp
using System.Linq;
using Masterly.Specification;
using Masterly.Specification.EntityFrameworkCore;

public interface ITenantOwned
{
    int TenantId { get; }
}

public class Invoice : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }
    public decimal Amount { get; set; }
}

public static class TenantQueryExtensions
{
    public static QuerySpecification<T> ForTenant<T>(this QuerySpecification<T> query, int tenantId)
    {
        query.Items["Tenant"] = tenantId;
        return query;
    }
}

public sealed class TenantStep : IQueryEvaluationStep
{
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Criteria;

    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification)
    {
        if (!typeof(ITenantOwned).IsAssignableFrom(typeof(T))
            || !specification.Items.TryGetValue("Tenant", out object? tenant))
            return source;

        int tenantId = (int)tenant!;
        return source.Where(e => ((ITenantOwned)e!).TenantId == tenantId);
    }
}
```

Create the evaluator once and pass it wherever one is accepted:

```csharp
QueryEvaluator evaluator = SpecificationEvaluator.Default.With(new TenantStep());

QuerySpecification<Invoice> query = Spec.Query<Invoice>().ForTenant(7).OrderBy(i => i.Amount);

List<Invoice> invoices = await db.Invoices.ToListAsync(query, evaluator: evaluator);
int count = await db.Invoices.CountAsync(query, evaluator: evaluator);
```

```sql
SELECT "i"."Id", "i"."Amount", "i"."TenantId"
FROM "Invoices" AS "i"
WHERE "i"."TenantId" = @tenantId
ORDER BY "i"."Amount"
```

> **Warning:** The default evaluator does not know your step and ignores the value in `Items`. For a rule that must never be forgotten, use a global query filter in Entity Framework Core, or override `Source` in a [repository](./repositories.md#with-entity-framework-core).

To use the evaluator in every repository of a context, pass it when you [register them](./repositories.md#with-entity-framework-core):

```csharp
services.AddRepositories<ShopContext>(SpecificationEvaluator.Default.With(new TenantStep()));
```

In a repository class of your own, pass it to the base constructor:

```csharp
public class TenantRepository<T>(ShopContext db)
    : RepositoryBase<T>(db, SpecificationEvaluator.Default.With(new TenantStep())) where T : class;
```

## Steps and phases

A step implements `IQueryEvaluationStep`: a `Phase`, and an `Apply` method that returns the source with its part added, or unchanged when the specification does not ask for it. The phase decides when it runs:

| `QueryEvaluationPhase` | Purpose | Runs for a count or a delete |
|---|---|---|
| `Criteria` | Decides which items match | yes |
| `Shaping` | Changes how items are loaded or ordered | no |
| `Paging` | Cuts the result down to one page | no |

Anything that changes which rows match must be a `Criteria` step. Otherwise the total count and the page disagree. Within a phase, steps run in the order they were added.

These are the built-in steps, in the order they run:

| Step | Phase | In `QueryEvaluator.Default` | In `SpecificationEvaluator.Default` |
|---|---|---|---|
| `WhereStep` | Criteria | yes | yes |
| `QueryFilterStep` | Criteria | | yes |
| `SearchStep` | Criteria | yes | |
| `LikeSearchStep` | Criteria | | yes |
| `IncludeStep` | Shaping | | yes |
| `OrderStep` | Shaping | yes | yes |
| `QueryOptionsStep` | Shaping | | yes |
| `PagingStep` | Paging | yes | yes |

Each has a shared `Instance`. `QueryOptionsStep` applies tracking, split queries, auto-includes and tags.

## QueryEvaluator

| Member | What it does |
|---|---|
| `QueryEvaluator.Default` | The standard LINQ steps only, in the core package |
| `SpecificationEvaluator.Default` | Every Entity Framework Core step |
| `new QueryEvaluator()` | The same steps as `QueryEvaluator.Default` |
| `new QueryEvaluator(steps)` | Only the steps you give |
| `Steps` | The steps in the order they run |
| `With(steps)` | A new evaluator that also runs these steps |
| `Replace<TStep>(step)` | A new evaluator in which every step of that type is replaced |
| `Evaluate(source, query)` | Applies the whole query |
| `Evaluate(source, query, criteriaOnly: true)` | Applies only the `Criteria` steps, as a count does |
| `Evaluate(source, projectedQuery)` | Applies the query and its projection |

Evaluators do not change after they are created, so one instance can be shared. The `Evaluate` methods are virtual, for the rare case where a list of steps is not enough.

```csharp
QueryEvaluator evaluator = SpecificationEvaluator.Default.With(new TenantStep());
QuerySpecification<Invoice> query = Spec.Query<Invoice>().ForTenant(7).Take(10);

IQueryable<Invoice> page = evaluator.Evaluate(db.Invoices, query);
IQueryable<Invoice> matching = evaluator.Evaluate(db.Invoices, query, criteriaOnly: true);
```

`Replace` keeps the position of the step. A replacement also matches derived types: `Replace<SearchStep>` replaces `LikeSearchStep`, which derives from it. When no step of the type is present, nothing changes.

### Changing how searches run

`SearchStep` builds the predicate for all searches: alternatives within a group, every group required. Derive from it and override `CreateLike` to use another function of your database. The pattern uses `LikePattern.EscapeCharacter` as its escape character.

```csharp
public sealed class CaseInsensitiveSearchStep : SearchStep
{
    private static readonly MethodInfo Lower = typeof(string).GetMethod(nameof(string.ToLower), [])!;

    private static readonly MethodInfo Like = typeof(DbFunctionsExtensions).GetMethod(
        nameof(DbFunctionsExtensions.Like), [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;

    protected override Expression CreateLike(Expression text, Expression pattern) => Expression.Call(
        Like,
        Expression.Constant(EF.Functions),
        Expression.Call(text, Lower),
        Expression.Call(pattern, Lower),
        Expression.Constant(LikePattern.EscapeCharacter.ToString()));
}
```

```csharp
QueryEvaluator evaluator = SpecificationEvaluator.Default.Replace<SearchStep>(new CaseInsensitiveSearchStep());

QuerySpecification<Customer> query = Spec.Query<Customer>().SearchFor("ALICE", c => c.Name);
List<Customer> found = await db.Customers.ToListAsync(query, evaluator: evaluator);
```

```sql
WHERE lower("c"."Name") LIKE @ToLower ESCAPE '\'
```

`BuildPredicate(searches)` is public, so other code can turn `query.Searches` into one expression. It returns null when there are no searches.

## Reading a query specification

A step, a cache or a logger can read everything a specification was told. All of these are read-only, except that `Items` is a dictionary you may write to.

| Property | Type | Set by |
|---|---|---|
| `Criteria` | `ISpecification<T>` | `Where`. Matches everything when no filter was added. |
| `Searches` | list of `SearchCriterion<T>` | `Search`, `SearchFor` |
| `Orderings` | list of `SortDescriptor` | `OrderBy`, `ThenBy` and the descending forms |
| `Includes` | list of `IncludeDescriptor` | `Include`, `ThenInclude` |
| `SkipCount`, `TakeCount` | `int?` | `Skip`, `Take`, `Page` |
| `SeekPredicate` | `Expression<Func<T, bool>>?` | `SeekAfter` and a keyset page |
| `Tracking` | `QueryTracking` | `AsTracking` and the no-tracking methods |
| `IsSplitQuery` | `bool` | `AsSplitQuery` |
| `IgnoresQueryFilters` | `bool` | `IgnoreQueryFilters` |
| `IgnoresAutoIncludes` | `bool` | `IgnoreAutoIncludes` |
| `Tags` | list of `string` | `TagWith` |
| `CacheKey` | `string?` | `WithCacheKey`, `EnableCache` |
| `CacheEnabled` | `bool` | True when there is a `CacheKey` |
| `CacheDuration` | `TimeSpan?` | `CacheFor` |
| `PostProcessor` | function or null | `PostProcess` |
| `Items` | `IDictionary<string, object?>` | You |

A projected specification adds:

| Property | Set by |
|---|---|
| `Selector` | `Select` |
| `ManySelector` | `SelectMany` |
| `ResultPostProcessor` | `PostProcessResults` |

The types in those lists:

| Type | Members |
|---|---|
| `SearchCriterion<T>` | `Selector`, `Pattern`, `Group`, and `IsMatch(item)` to check one object in memory |
| `SortDescriptor` | `KeySelector`, `Descending` |
| `IncludeDescriptor` | `Path`, such as `Orders.Items`. Always one of the two below. |
| `ExpressionInclude` | `Steps`, the include followed by each `ThenInclude` |
| `StringInclude` | The `Path` as you wrote it |
| `QueryTracking` | `Default`, `Tracking`, `NoTracking`, `NoTrackingWithIdentityResolution` |

Their `ToString()` gives readable text, which `Describe()` uses.

```csharp
QuerySpecification<Customer> query = Spec.Query<Customer>()
    .Include(c => c.Orders).ThenInclude(o => o.Items)
    .OrderByDescending(c => c.Balance)
    .Take(5);

foreach (SortDescriptor ordering in query.Orderings)
    Console.WriteLine(ordering);

foreach (IncludeDescriptor include in query.Includes)
    Console.WriteLine(include.Path);
```

```text
Balance DESC
Orders.Items
```

## Example: a cache

The library records cache settings but stores nothing. This is all it takes to act on them, here with `IMemoryCache`:

```csharp
public class CachedQueries(ShopContext db, IMemoryCache cache)
{
    public async Task<List<T>> ListAsync<T>(QuerySpecification<T> query) where T : class
    {
        if (!query.CacheEnabled)
            return await db.Set<T>().ToListAsync(query);

        return (await cache.GetOrCreateAsync(query.CacheKey!, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = query.CacheDuration ?? TimeSpan.FromMinutes(1);
            return db.Set<T>().ToListAsync(query);
        }))!;
    }
}
```

The key is used as you gave it. Put everything that distinguishes the query into it, for example `EnableCache("customers", category, page)`. Combine it with `AsNoTracking()`, so that cached entities do not stay attached to a context.

## Writing your own include continuations

`Include` returns an `IncludableQuerySpecification<T, TProperty>`. It implements `IIncludableQuerySpecification<T, TProperty>`, whose two members are `Specification` and `Navigation`. `ThenInclude` is an extension on that interface, so you can add continuations of your own:

```csharp
public static class ShopIncludes
{
    public static IncludableQuerySpecification<T, List<OrderItem>> ThenIncludeItems<T>(
        this IIncludableQuerySpecification<T, IEnumerable<Order>> source) =>
        source.ThenInclude(o => o.Items);
}
```

```csharp
QuerySpecification<Customer> query = Spec.Query<Customer>()
    .Include(c => c.Orders).ThenIncludeItems();
```

## Edge cases and limits

- **Do not cast the query.** A step is generic over `T`. `(IQueryable<T>)owned.Where(...)` on an `IQueryable<ITenantOwned>` fails with `InvalidCastException` in Entity Framework Core. Cast the element inside the lambda, as `TenantStep` does.
- **Keep builder methods last in the chain**, or give them an overload for `QuerySpecification<T, TResult>`. `ForTenant` returns `QuerySpecification<T>`, so a chain that continues after it from a projected specification is no longer typed as projected.
- **In memory, steps do not run.** `Evaluate(items)`, `IsSatisfiedBy` and `InMemoryRepository<T>` read the specification directly, so a custom step has no effect there.
- **`SelectMany` queries** skip the `Paging` steps. The evaluator applies `Skip` and `Take` itself, after flattening.
- **`Clone()`** copies the `Items` dictionary, but not the objects in it.
- **Older C# versions.** With C# 12, pass the steps as a collection: `With([new TenantStep()])`.

## See also

- [Query specifications](./query-specifications.md)
- [Entity Framework Core](./entity-framework-core.md)
- [API reference](../reference/api-core.md)
