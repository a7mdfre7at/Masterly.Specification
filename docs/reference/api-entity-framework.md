---
title: "API Reference: Entity Framework Core"
sidebar_label: "Entity Framework Core"
description: "Every public type and member of the Masterly.Specification.EntityFrameworkCore package."
---

Everything is in the namespace `Masterly.Specification.EntityFrameworkCore`. The core package has [its own page](./api-core.md).

This page is generated from the assemblies and their XML documentation by `website/scripts/GenerateApiReference.cs`; do not edit it by hand. Members inherited from a base type are listed on the base type.

## ContextFactoryRepositoryBase of T, TContext

`abstract class ContextFactoryRepositoryBase<T, TContext> : IRepository<T>`

A repository that creates a fresh context for every operation from an `IDbContextFactory`. Use it where a context cannot be shared for the lifetime of a scope, such as Blazor Server components and background services. When nothing needs adjusting, `services.AddContextFactoryRepositories<AppDbContext>()` registers repositories without a class of your own.

| Member | Description |
|---|---|
| `AddAsync(T entity, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<IReadOnlyList<T>>` | Same as the member it overrides or implements. |
| `AnyAsync(CancellationToken cancellationToken = default) : Task<bool>` | Same as the member it overrides or implements. |
| `AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<bool>` | Same as the member it overrides or implements. |
| `AsAsyncEnumerable(QuerySpecification<T> specification) : IAsyncEnumerable<T>` | Same as the member it overrides or implements. |
| `CountAsync(CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Same as the member it overrides or implements. |
| `GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `ListAsync(CancellationToken cancellationToken = default) : Task<List<T>>` | Same as the member it overrides or implements. |
| `ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<List<T>>` | Same as the member it overrides or implements. |
| `ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<List<TResult>>` | Same as the member it overrides or implements. |
| `PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<PagedResult<T>>` | Same as the member it overrides or implements. |
| `PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<PagedResult<TResult>>` | Same as the member it overrides or implements. |
| `SaveChangesAsync(CancellationToken cancellationToken = default) : Task<int>` | Every operation saves with its own context, so there is never anything left to save. Always returns zero. |
| `SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Same as the member it overrides or implements. |
| `UpdateAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |

## RepositoryBase of T

`abstract class RepositoryBase<T> : IRepository<T>`

A repository over a `DbContext`. Derive from it to adjust how a repository behaves; every method is virtual. When nothing needs adjusting, `services.AddRepositories<AppDbContext>()` registers repositories without a class of your own.

| Member | Description |
|---|---|
| `protected Context : DbContext` | Gets the context the repository works with. |
| `protected Evaluator : QueryEvaluator` | Gets the evaluator that turns query specifications into queries. |
| `protected Source : IQueryable<T>` | Gets the query every read starts from. Override it to apply something to all of them. |
| `AddAsync(T entity, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<IReadOnlyList<T>>` | Same as the member it overrides or implements. |
| `AnyAsync(CancellationToken cancellationToken = default) : Task<bool>` | Same as the member it overrides or implements. |
| `AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<bool>` | Same as the member it overrides or implements. |
| `AsAsyncEnumerable(QuerySpecification<T> specification) : IAsyncEnumerable<T>` | Same as the member it overrides or implements. |
| `CountAsync(CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Removes every entity that matches the specification and returns how many were removed. |
| `FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Same as the member it overrides or implements. |
| `GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `ListAsync(CancellationToken cancellationToken = default) : Task<List<T>>` | Same as the member it overrides or implements. |
| `ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<List<T>>` | Same as the member it overrides or implements. |
| `ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<List<TResult>>` | Same as the member it overrides or implements. |
| `PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<PagedResult<T>>` | Same as the member it overrides or implements. |
| `PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<PagedResult<TResult>>` | Same as the member it overrides or implements. |
| `SaveChangesAsync(CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Same as the member it overrides or implements. |
| `UpdateAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |

## SpecificationQueryableExtensions

`static class SpecificationQueryableExtensions`

Applies specifications to Entity Framework Core queries and runs them.

| Member | Description |
|---|---|
| `AnyAsync<T>(this IQueryable<T> source, QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = default) : Task<bool>` | Returns whether any entity matches the query specification. |
| `CountAsync<T>(this IQueryable<T> source, QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = default) : Task<int>` | Counts the entities that match the query specification. Ordering, paging and includes are left out of the count. |
| `ExecuteDeleteAsync<T>(this IQueryable<T> source, QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = default) : Task<int>` | Deletes every entity that matches the query specification with a single command, without loading them, and returns how many were deleted. Ordering and paging are ignored. |
| `ToListAsync<T>(this IQueryable<T> source, QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = default) : Task<List<T>>` | Runs the query specification and returns the results, after its post-processing if it has any. |
| `ToListAsync<T, TResult>(this IQueryable<T> source, QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = default) : Task<List<TResult>>` | Runs the projected query specification and returns the results, after its post-processing if it has any. |
| `ToPagedResultAsync<T>(this IQueryable<T> source, QuerySpecification<T> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = default) : Task<PagedResult<T>>` | Runs the query specification and a count of everything that matches it, and returns both as one page. |
| `ToPagedResultAsync<T, TResult>(this IQueryable<T> source, QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default, QueryEvaluator? evaluator = default) : Task<PagedResult<TResult>>` | Runs the projected query specification and a count of everything that matches it, and returns both as one page. |
| `WithSpecification<T>(this IQueryable<T> source, ISpecification<T> specification) : IQueryable<T>` | Filters this query by a specification. |
| `WithSpecification<T>(this IQueryable<T> source, QuerySpecification<T> specification, QueryEvaluator? evaluator = default) : IQueryable<T>` | Applies a query specification to this query: filter, search, includes, ordering, loading options and paging. The result is still a query and can be composed further. |
| `WithSpecification<T, TResult>(this IQueryable<T> source, QuerySpecification<T, TResult> specification, QueryEvaluator? evaluator = default) : IQueryable<TResult>` | Applies a projected query specification to this query. |

## DependencyInjection

### RepositoryServiceCollectionExtensions

`static class RepositoryServiceCollectionExtensions`

Registers repositories in a service collection.

| Member | Description |
|---|---|
| `AddContextFactoryRepositories<TContext>(this IServiceCollection services, QueryEvaluator? evaluator = default) : IServiceCollection` | Registers a repository for every entity type that creates a fresh `TContext` for each operation, behind the same interfaces as `AddRepositories`. Use it where a context cannot be shared for the lifetime of a scope, such as Blazor Server components and background services. Register the factory itself with `AddDbContextFactory` or `AddPooledDbContextFactory`. |
| `AddRepositories<TContext>(this IServiceCollection services, QueryEvaluator? evaluator = default) : IServiceCollection` | Registers a scoped repository over `TContext` for every entity type, behind `IRepository`, `IReadRepository` and the interfaces those are made of. Register the context itself as usual, for example with `AddDbContext`. |

## Evaluation

### IncludeStep

`sealed class IncludeStep : IQueryEvaluationStep`

Applies the includes of a query specification with `Include` and `ThenInclude`.

| Member | Description |
|---|---|
| `Instance : IncludeStep` | Gets the shared instance. |
| `Phase : QueryEvaluationPhase` | Same as the member it overrides or implements. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Same as the member it overrides or implements. |

### LikeSearchStep

`sealed class LikeSearchStep : SearchStep`

Applies the searches of a query specification as SQL `LIKE`.

| Member | Description |
|---|---|
| `Instance : LikeSearchStep` | Gets the shared instance. |

### QueryFilterStep

`sealed class QueryFilterStep : IQueryEvaluationStep`

Bypasses the model's global query filters when a query specification asks for it.

| Member | Description |
|---|---|
| `Instance : QueryFilterStep` | Gets the shared instance. |
| `Phase : QueryEvaluationPhase` | Same as the member it overrides or implements. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Same as the member it overrides or implements. |

### QueryOptionsStep

`sealed class QueryOptionsStep : IQueryEvaluationStep`

Applies the options of a query specification that change how Entity Framework loads the results without changing which results there are: tracking, split queries, auto-includes and tags.

| Member | Description |
|---|---|
| `Instance : QueryOptionsStep` | Gets the shared instance. |
| `Phase : QueryEvaluationPhase` | Same as the member it overrides or implements. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Same as the member it overrides or implements. |

### SpecificationEvaluator

`static class SpecificationEvaluator`

The evaluator that applies query specifications to Entity Framework Core queries.

| Member | Description |
|---|---|
| `Default : QueryEvaluator` | Gets the evaluator with every Entity Framework step: filter, global query filters, `LIKE` search, includes, ordering, loading options and paging. |
