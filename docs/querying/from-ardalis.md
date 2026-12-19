---
title: "Coming from Ardalis.Specification"
sidebar_label: "From Ardalis"
description: "Find the counterpart of each Ardalis.Specification feature, and the behaviour that differs when you move."
---

If you know Ardalis.Specification, most of what you know carries over. Everything its core and Entity Framework Core packages offer has a counterpart here, often under the same name. This page maps one to the other and lists the differences that can surprise you.

A specification looks the same, apart from the base class:

```csharp
using Masterly.Specification;

// Ardalis: public class ActiveCustomers : Specification<Customer>
public class ActiveCustomers : QuerySpecification<Customer>
{
    public ActiveCustomers(int page)
    {
        Query.Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Skip((page - 1) * 20)
            .Take(20);
    }
}
```

`Query.` is optional. You can call `Where(...)` and the others directly.

> **Note:** Both libraries have a `Specification<T>` and an `ISpecification<T>`. Here those names mean a single yes-or-no condition. The counterpart of an Ardalis specification, which describes a whole query, is `QuerySpecification<T>`.

## What maps to what

| Ardalis.Specification | Masterly.Specification |
|---|---|
| `class X : Specification<T>` with `Query.Where(...)` | `class X : QuerySpecification<T>` |
| `Specification<T, TResult>` | `QuerySpecification<T, TResult>` |
| `Where`, `OrderBy`, `ThenBy`, `Skip`, `Take`, `Include`, `ThenInclude`, `Select`, `SelectMany` | Same names |
| Overloads with a `bool condition` | An optional `condition:` parameter on [most builder methods](./query-specifications.md#optional-parts) |
| `Search(selector, term, group)` | `Search(selector, pattern, group)`, plus `SearchFor` and `LikePattern` for text typed by a user |
| `AsNoTracking`, `AsNoTrackingWithIdentityResolution`, `AsTracking`, `AsSplitQuery`, `IgnoreQueryFilters`, `IgnoreAutoIncludes`, `TagWith` | Same names |
| `EnableCache`, `WithCacheKey` | Same names, plus `CacheFor` |
| `PostProcessingAction` | `PostProcess`, and `PostProcessResults` on a projected specification |
| `Items` | `Items` |
| `WithProjectionOf` | `WithProjectionOf` |
| `spec.Evaluate(items)`, `spec.IsSatisfiedBy(item)` | Same names |
| `ISpecificationEvaluator`, `IEvaluator`, `evaluateCriteriaOnly` | `QueryEvaluator`, `IQueryEvaluationStep`, `criteriaOnly` |
| `dbSet.WithSpecification(spec)` | `dbSet.WithSpecification(spec)` |
| `IRepositoryBase<T>`, `IReadRepositoryBase<T>`, `RepositoryBase<T>` | `IRepository<T>`, `IReadRepository<T>`, `RepositoryBase<T>` |
| A repository class and its registration for each project | `services.AddRepositories<ShopContext>()`, or a class derived from `RepositoryBase<T>` |
| `ISingleResultSpecification<T>` | Not needed: `SingleOrDefaultAsync` accepts any query specification |
| Entity Framework 6 package | Not provided |

## What behaves differently

- **`Skip` and `Take` twice.** The second call replaces the first value instead of throwing.
- **`Select` and `SelectMany`** can appear anywhere in a chain. The methods after them keep the projection.
- **Paging with `SelectMany`** applies to the flattened results, not to the parents. `Take(10)` returns ten orders, not the orders of ten customers.
- **`DeleteRangeAsync(specification)`** deletes in the database with one statement, without loading the entities. Ordering and paging are ignored.
- **`OrderBy` twice.** The second call replaces the first ordering instead of failing when the query runs.
- **Sorting by a key that can be null.** The SQL puts a null test before the key, so that null sorts first on every database. See [Paging](./paging.md#null-sort-keys).

## What is added

- Specifications compose with `&`, `|`, `^` and `!`, and with everything else in this library. See [Combining](../core/combining.md).
- `SearchFor`, which treats user text literally
- Ordering from text, with a list of allowed members
- [Keyset paging](./paging.md#keyset-paging) and `PageRequest`
- `PageAsync` and `ToPagedResultAsync`, which return a page with its total
- `Clone()` and `Describe()`
- [`InMemoryRepository<T>`](./repositories.md#inmemoryrepository) for tests

## Moving step by step

1. Install `Masterly.Specification` and `Masterly.Specification.EntityFrameworkCore`. The two libraries can be installed side by side.
2. Convert one specification at a time: change the `using` and the base class. Keep the namespaces of both libraries out of the same file, because several type names are the same.
3. Where a specification used `Skip`, `Take` or `SelectMany`, check it against the list above.
4. Move the repositories last. Change the interfaces in the code that uses them, and replace your repository class and its registration with one line:

```csharp
services.AddRepositories<ShopContext>();
```

If your class adds behaviour of its own, keep it and derive it from this library's `RepositoryBase<T>` instead. See [Your own repository class](./repositories.md#your-own-repository-class).

5. Move single conditions that you copied between specifications into a `Specification<T>`, and use them with `Where(new InStockSpecification())`. See [Defining specifications](../core/defining-specifications.md).

## See also

- [Query specifications](./query-specifications.md)
- [Repositories](./repositories.md)
- [Entity Framework Core](./entity-framework-core.md)
