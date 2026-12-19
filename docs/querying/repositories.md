---
title: "Repositories"
description: "Read and change entities through IRepository, with an in-memory version for tests and base classes for Entity Framework Core."
---

A repository hides where entities are stored from the code that uses them. The usual problem is that it grows a method for every query. Here the query is an object, so one small set of methods serves them all: `IReadRepository<T>` for reading, and `IRepository<T>`, which adds changes.

```csharp
using System.Threading.Tasks;
using Masterly.Specification;

public class CustomerService(IRepository<Customer> customers)
{
    public Task<PagedResult<Customer>> Search(string? text, int page) =>
        customers.PageAsync(Spec.Query<Customer>()
            .Where(c => c.IsActive)
            .SearchFor(text, c => c.Name, c => c.Email)
            .OrderBy(c => c.Name)
            .ThenBy(c => c.Id)
            .Page(page, 20));

    public Task<int> RemoveInactive() =>
        customers.DeleteRangeAsync(Spec.Where<Customer>(c => !c.IsActive));
}
```

The interfaces are in the core package. The [base classes for Entity Framework Core](#with-entity-framework-core) are in `Masterly.Specification.EntityFrameworkCore`.

## Reading

| `IReadRepository<T>` | Returns | Plain `ISpecification<T>` | Projected |
|---|---|---|---|
| `GetByIdAsync(id)` | The entity with that key, or null | | |
| `ListAsync()` | Every entity | | |
| `ListAsync(spec)` | What the specification selects | yes | yes |
| `FirstOrDefaultAsync(spec)` | The first result, or the default value | yes | yes |
| `SingleOrDefaultAsync(spec)` | The only result, or the default value. Throws `InvalidOperationException` for more than one. | yes | yes |
| `PageAsync(spec)` | One page and the total, see [Paging](./paging.md) | no | yes |
| `CountAsync()`, `AnyAsync()` | Over every entity | | |
| `CountAsync(spec)`, `AnyAsync(spec)` | Over the matching entities. Ordering and paging are ignored. | yes | |
| `AsAsyncEnumerable(spec)` | A stream of the entities | no | no |

All methods with `spec` take a [query specification](./query-specifications.md). "Plain" marks those that also accept an `ISpecification<T>` directly. "Projected" marks those that return `TResult` for a `QuerySpecification<T, TResult>`. `T` must be a class, and every method except `AsAsyncEnumerable` takes an optional `CancellationToken`.

```csharp
Customer? customer = await repository.GetByIdAsync(1);
int rich = await repository.CountAsync(Spec.Where<Customer>(c => c.Balance > 1000));

List<string> names = await repository.ListAsync(
    Spec.Query<Customer>().OrderBy(c => c.Name).Select(c => c.Name));

await foreach (Customer item in repository.AsAsyncEnumerable(Spec.Query<Customer>().OrderBy(c => c.Id)))
    Console.WriteLine(item.Name);
```

Specification classes go wherever a specification does. The call then reads like the question it asks:

```csharp
using System.Linq.Expressions;

public class CustomerWithBalanceOver(decimal amount) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance > amount;
}
```

```csharp
int richToo = await repository.CountAsync(new CustomerWithBalanceOver(1000));
```

`AsAsyncEnumerable` streams the results one by one. When the specification has a `PostProcess` function, the whole result is loaded before the first item.

## Changing

| `IRepository<T>` adds | What it does | Returns |
|---|---|---|
| `AddAsync(entity)` | Adds one entity | The entity |
| `AddRangeAsync(entities)` | Adds several | The entities |
| `UpdateAsync(entity)`, `UpdateRangeAsync(entities)` | Saves changed entities | The number of records written |
| `DeleteAsync(entity)`, `DeleteRangeAsync(entities)` | Removes entities | The number of records written |
| `DeleteRangeAsync(spec)` | Removes every match. Takes a query specification or a plain one. | The number removed |
| `SaveChangesAsync()` | Saves changes made outside the other methods | The number of records written |

Each change is saved before the method returns.

> **Warning:** `DeleteRangeAsync(spec)` ignores ordering and paging. With `Take(1)` it still removes every match, not one.

## Asking for less

`IReadRepository<T>` and `IRepository<T>` are made of smaller interfaces. A class that needs only one of them can ask for that one, which says what it does with the data and leaves less to implement in a test double:

| Interface | Methods |
|---|---|
| `IEntityFinder<T>` | `GetByIdAsync`, `FirstOrDefaultAsync`, `SingleOrDefaultAsync` |
| `IEntityLister<T>` | `ListAsync`, `PageAsync`, `AsAsyncEnumerable` |
| `IEntityCounter<T>` | `CountAsync`, `AnyAsync` |
| `IReadRepository<T>` | The three above |
| `IWriteRepository<T>` | `AddAsync`, `UpdateAsync`, `DeleteAsync`, their `Range` versions and `SaveChangesAsync` |
| `IRepository<T>` | `IReadRepository<T>` and `IWriteRepository<T>` |

```csharp
public class CustomerStatistics(IEntityCounter<Customer> customers)
{
    public Task<int> Active() => customers.CountAsync(Spec.Where<Customer>(c => c.IsActive));
}
```

Every repository implements all of them. With dependency injection, register each interface you ask for, as you do for `IReadRepository<T>`.

If you write a repository of your own with explicit interface implementations, name the interface that declares the method: `Task<int> IEntityCounter<Customer>.CountAsync(...)`, not `IReadRepository<Customer>.CountAsync`. Ordinary public methods need nothing special.

## InMemoryRepository

`InMemoryRepository<T>` implements `IRepository<T>` over a list. It evaluates specifications exactly as `Evaluate` does, which makes it a good stand-in for a database in tests:

```csharp
IRepository<Customer> customers = new InMemoryRepository<Customer>(
[
    new Customer { Id = 1, Name = "Alice", IsActive = true },
    new Customer { Id = 2, Name = "Bob", IsActive = false }
]);

int removed = await new CustomerService(customers).RemoveInactive(); // 1
```

- Both constructor parameters are optional: the starting entities, and a key selector for `GetByIdAsync`.
- Without a key selector, a public property named `Id` is used. A type that has none throws `InvalidOperationException` when you call `GetByIdAsync`.
- The id must have the same type as the key. `GetByIdAsync(2L)` does not find an `int` key of 2.
- It is thread-safe. Queries run over a snapshot, so a change made at the same time does not break them.
- Entities are held by reference. `UpdateAsync` has nothing to copy, and returns 1 when the entity is in the repository and 0 when it is not.
- Includes, tracking and the other provider options are ignored. `SaveChangesAsync` returns 0.
- Keys are not generated. An entity added without an `Id` keeps its default.

```csharp
InMemoryRepository<OrderItem> items = new(keySelector: item => item.Sku);
await items.AddAsync(new OrderItem { Sku = "SKU-1", Quantity = 2 });

OrderItem? found = await items.GetByIdAsync("SKU-1");
```

## With Entity Framework Core

Register the context as usual, then add the repositories for it:

```csharp
using Masterly.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

services.AddDbContext<ShopContext>(options => options.UseSqlite(connectionString));
services.AddRepositories<ShopContext>();
```

Your classes can now ask for `IRepository<T>` or `IReadRepository<T>` of any entity type in the context, or for one of the [smaller interfaces](#asking-for-less) they are made of. The repositories are scoped and share the context of their scope.

- To use your own [evaluator](./extending-evaluation.md), pass it: `services.AddRepositories<ShopContext>(evaluator)`.
- Calling it again for the same context and evaluator does nothing. A different context or evaluator throws `InvalidOperationException`, because `IRepository<Customer>` can only resolve to one repository. For a second context, derive a class as shown below and register it for each entity type.

### Your own repository class

Derive from `RepositoryBase<T>` to change how a repository behaves. Every method is virtual. A derived class also has these protected members:

| Member | Purpose |
|---|---|
| `Context` | The `DbContext` |
| `Source` | The query that every read starts from. Override it to restrict them all. |
| `Evaluator` | The evaluator in use. Pass your own as the second argument of the base constructor. |

Every read goes through `Source`, `GetByIdAsync` included, and so does `DeleteRangeAsync` with a specification. Overriding it is therefore enough to limit a repository to active customers, or to one tenant:

```csharp
public class ActiveCustomerRepository(ShopContext db) : RepositoryBase<Customer>(db)
{
    protected override IQueryable<Customer> Source => base.Source.Where(c => c.IsActive);
}
```

Register it for its entity type, before or after `AddRepositories`. It is then used for customers, and the general repository for everything else:

```csharp
services.AddRepositories<ShopContext>();
services.AddScoped<IRepository<Customer>, ActiveCustomerRepository>();
services.AddScoped<IReadRepository<Customer>, ActiveCustomerRepository>();
```

> **Warning:** Register it for every interface your code asks for. One you leave out still resolves to the general repository, without the restriction.

To replace the repository of every entity type, derive a generic class and register that instead of calling `AddRepositories`:

```csharp
public class Repository<T>(ShopContext db) : RepositoryBase<T>(db) where T : class;
```

```csharp
services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
services.AddScoped(typeof(IReadRepository<>), typeof(Repository<>));
```

`GetByIdAsync` queries the primary key:

- It does not return entities that were added but not saved, and global query filters apply.
- It works with any single-column key, including value-converted strongly typed ids without equality operators. Composite keys are not supported.
- The id may have the key's own type, another type the key compares with (an `int` for a `long` key), or be a boxed object.

### A context per operation

Where one context cannot be shared for a whole scope, as in Blazor Server and background services, register a context factory and the repositories that use it:

```csharp
services.AddDbContextFactory<ShopContext>(options => options.UseSqlite(connectionString));
services.AddContextFactoryRepositories<ShopContext>();
```

Each operation then creates a context and disposes it. Entities come back detached: pass them to `UpdateAsync` to save changes. `SaveChangesAsync` always returns 0, because nothing is left to save.

The repositories are transient and hold no context, so a singleton such as a hosted service can take one in its constructor. This needs a singleton factory, which is the default of `AddDbContextFactory`.

`AddContextFactoryRepositories` registers the same interfaces as `AddRepositories`, takes the same optional evaluator, and treats your own registrations the same way. Call one of the two: adding both throws `InvalidOperationException`.

To change how these repositories behave, derive from `ContextFactoryRepositoryBase<T, TContext>` and register your class:

```csharp
public class FactoryRepository<T>(IDbContextFactory<ShopContext> factory)
    : ContextFactoryRepositoryBase<T, ShopContext>(factory) where T : class;
```

```csharp
services.AddTransient(typeof(IRepository<>), typeof(FactoryRepository<>));
services.AddTransient(typeof(IReadRepository<>), typeof(FactoryRepository<>));
```

This class has no `Context`, `Source` or `Evaluator` to override, but its methods are virtual and its constructor accepts an evaluator.

### Deleting

| Call | What happens |
|---|---|
| `DeleteRangeAsync(spec)` on a relational database | One `DELETE` statement. Nothing is loaded, and the change tracker is bypassed. |
| `DeleteRangeAsync(spec)` on another provider | The matching entities are loaded and removed |
| `DeleteAsync(entity)`, `DeleteRangeAsync(entities)` | The entities are removed through the change tracker. A whole range takes one pass over it and one save. |

```sql
DELETE FROM "Orders" AS "o"
WHERE "o"."Total" < 50.0
```

When you delete detached entities:

- Their principals, such as the customer of an order, are not attached.
- Of the dependents that a deleted principal lists, only those whose foreign key still names it are deleted or released. An entity that was moved elsewhere is kept, whether it is tracked or detached. So is one whose optional cascading key was cleared.
- A deleted entity is removed from the navigations of the untracked principals it points to, so deleting such a principal later still works.
- Entities that share one principal row through separate instances, or whose principal is already tracked, can be deleted in one range.

On a provider that is not relational, `DeleteRangeAsync(spec)` loads the rows as new instances, so it does not cascade to an entity that was moved off them either.

## Updating detached entities

With `RepositoryBase<T>`, you can load an entity without tracking, change it, and pass it to `UpdateAsync`. This is what it writes:

| Part of the entity | What `UpdateAsync` does |
|---|---|
| Its own columns | Writes them all |
| Owned entities (`OwnsOne`, `OwnsMany`) | Writes those that differ from the database |
| An owned reference set to null | Removes the stored value and everything owned beneath it |
| A reference navigation moved to another row | Writes the foreign key only |
| Many-to-many links to entities the context tracks | Inserts new links and keeps stored ones |
| Related entities, such as an included customer | Never saves them. Update those separately. |

It does not fail when the context already tracks another instance of the same principal.

### Foreign key or navigation

An order may have both a `CustomerId` and a loaded `Customer`. `UpdateAsync` saves whichever of the two you changed:

```csharp
Repository<Order> orderRepository = new(db);

Order order = await db.Orders.AsNoTracking().Include(o => o.Customer).FirstAsync(o => o.CustomerId == 1);

order.CustomerId = 2; // order.Customer still points to customer 1
await orderRepository.UpdateAsync(order);
```

| You changed | Saved |
|---|---|
| Only the foreign key, to a value that is not the default | The foreign key |
| Only the navigation | The key of the new principal |
| Both, to different rows | Nothing. Throws `InvalidOperationException`. |

This holds when the context already tracks the old principal, and when the old principal comes earlier in the same `UpdateRangeAsync` call. The same rule applies to the foreign keys of owned entities, such as `order.Address.CountryId = 8` with `Address.Country` still loaded. The navigation object you pass is not modified.

A foreign key at its default value (`0` or `null`, in every part) may be one you never set, so it is decided differently:

- The navigation points to another row than the stored one: the navigation is saved, as in `new Member { Id = 1, Team = team }`.
- The navigation still points to the stored row: the key is saved when it is `null` on an optional reference, or names an existing row. Query filters are ignored for this check. Otherwise the navigation is kept.

So to clear an optional reference, or to move to the row whose key is `0`, setting the key is enough. To move a required reference when its default key names no row, set the navigation.

More rules for special cases:

- A composite key with at least one part that is not at its default follows the normal rule.
- A shadow foreign key always takes the navigation's value.
- A navigation to a principal whose generated key is still at its default (`0`, or the configured sentinel) is treated as a new principal and ignored. Set the foreign key, or configure `HasSentinel`, to reference a stored row with that key.
- After a changed foreign key was saved while the navigation still pointed to the old row, later updates of the same instance, on any context, keep treating that navigation as unchanged. To move the reference by navigation after that, assign a different instance, or clear it and assign it again.
- A navigation left null does not override a foreign key you set, even when a tracked principal still lists the entity. A key you never set still takes that principal.
- Keys are compared with their Entity Framework Core value comparers, so `byte[]` and value-converted keys work.

### Owned entities

- Each owned entry costs one extra `SELECT`. Entities without owned types cost nothing extra. An owned reference that is null also costs one query.
- Every owned entity is compared, including one whose foreign key is filled in from its navigation.
- Owned items without a key, or with a key that is not stored yet, are inserted. Items removed from a collection are not deleted.
- An item is matched to its stored row by its key and its owner. An item whose key belongs to another owner's item is inserted, not updated.
- `DbUpdateException` is thrown when an owned entity uses the key of another item, stored or tracked, or when one entity uses the same key twice. The other item's row is left as it was.
- Stored owned data is looked up without query filters. A soft-deleted owner that is restored in the same update therefore loses the owned references cleared on it.
- Setting an owned reference to null sets shared columns to `NULL`, deletes separate owned rows (nested references and keyed collections included) and clears a JSON column. It also works for an owned reference inside another owned type. Rows of other entities are left alone, even when the owned type loads them automatically.

### Many-to-many links

A stored link is recognised by its two foreign keys, ignoring query filters, at one lookup for each link the update creates. This works when the join entity uses the composite key of both foreign keys, when it has a key of its own (also a shadow key on a shared-type entity), and when its foreign keys point at alternate keys. The other side may be an entity that was updated earlier on the same context.

### What is left as stored

- **An owned collection whose key is a shadow property**, which is what `OwnsMany` maps by convention. Items added, changed or removed are not saved, also when the reference above them is cleared. Give the owned type a key property, or update the entity while the context tracks it.
- **Other shadow properties of an owned entity.** Load the entity tracked to change those. The exception is a shadow foreign key behind a loaded navigation: the principal's key is saved.

### When an update fails

- An update that fails before it reaches the database saves nothing. That covers the refusals above and a failed or cancelled read. The entity is left on the context as it was before the call, so a later save does not write it.
- Entities that the context already tracked keep their pending changes and foreign keys. Stored owned values that the call had started to remove stay in place.
- In `UpdateRangeAsync` this applies to the entity that failed. The ones before it stay marked as modified, and a later save writes them.
- When the database itself refuses the update, the entity stays tracked, as usual with Entity Framework Core.

### Changes by someone else

When a foreign key property and its navigation disagree, `UpdateAsync` reads the stored row to see which one you changed. If another writer changed the foreign key after you read the entity, that cannot be told apart from your own change. The update may then throw the exception for "both changed", or keep the stored key instead of your navigation. Give the entity a concurrency token (`[ConcurrencyCheck]` or `IsRowVersion()`) when that matters. Entity Framework Core then refuses the stale update with `DbUpdateConcurrencyException`.

### Entities the context already tracks

Updating or deleting a principal never changes the foreign key of a tracked entity, neither of the dependents it lists nor of those that point to it. When an update attaches a principal, a tracked entity that was moved off it but still points to it has that navigation cleared, as Entity Framework Core does when the key changes.

## Edge cases and limits

- `PageAsync` and `AsAsyncEnumerable` do not accept a plain `ISpecification<T>`. Wrap it: `Spec.Query<T>().Where(specification)`.
- `AsAsyncEnumerable` has no version for projections. A projected specification passed to it streams the unprojected entities.
- On a provider that is not relational, the base classes search in memory instead of with `LIKE`. See [Entity Framework Core](./entity-framework-core.md#providers-that-are-not-relational).

## See also

- [Query specifications](./query-specifications.md)
- [Entity Framework Core](./entity-framework-core.md): the same queries without a repository
- [Testing](../guides/testing.md)
