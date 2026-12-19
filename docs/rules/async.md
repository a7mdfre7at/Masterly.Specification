---
title: "Async specifications"
description: "Write checks that need I/O, such as a uniqueness lookup, and combine them with ordinary specifications so the cheap checks run first."
---

Some rules cannot be decided from the object alone. "The e-mail address is not taken" needs a database query, and "the customer is not on the block list" may need a web service. `IAsyncSpecification<T>` covers these checks. It combines with ordinary specifications, so the expensive lookup runs only when the cheap checks pass.

```csharp
using Masterly.Specification;

// dbContext and cancellationToken come from your application
IAsyncSpecification<Customer> emailIsUnique = AsyncSpec.Create<Customer>(async (customer, token) =>
    !await dbContext.Customers.AnyAsync(c => c.Email == customer.Email, token));

ISpecification<Customer> wellFormed = Spec.Where<Customer>(c => c.Email != null && c.Email.Contains("@"));

// The cheap check runs first; the lookup runs only when it passes.
IAsyncSpecification<Customer> canRegister = wellFormed.ToAsync().And(emailIsUnique);

Customer newcomer = new() { Name = "Nour", Email = "nour@example.com" };
bool ok = await canRegister.IsSatisfiedByAsync(newcomer, cancellationToken);   // true
```

Asynchronous specifications are evaluated **in memory only**. They have no expression, so they cannot filter an `IQueryable<T>` or be traced, described or simplified.

## Creating one

`AsyncSpec.Create` turns a delegate into an asynchronous specification:

```csharp
// With a cancellation token and a ValueTask
IAsyncSpecification<Customer> notBlocked = AsyncSpec.Create<Customer>(async (customer, token) =>
    !await service.IsBlockedAsync(customer.Email, token));

// Without a token, from any method that returns Task<bool>
IAsyncSpecification<Customer> hasCredit = AsyncSpec.Create<Customer>(customer => service.HasCreditAsync(customer.Id));
```

| Overload | Use it when |
|----------|-------------|
| `Create(Func<T, CancellationToken, ValueTask<bool>>)` | the check can be cancelled; an `async (x, token) => ...` lambda fits |
| `Create(Func<T, Task<bool>>)` | you already have a method that returns `Task<bool>` and takes no token |

For a check with dependencies, implement the interface. It has one method:

```csharp
internal sealed class BlocklistSpecification(IBlocklist blocklist) : IAsyncSpecification<Customer>
{
    public async ValueTask<bool> IsSatisfiedByAsync(Customer customer, CancellationToken cancellationToken = default) =>
        !await blocklist.IsBlockedAsync(customer.Email, cancellationToken);
}
```

## Combining

| Call | Satisfied when | Stops early |
|------|----------------|-------------|
| `first.And(second)` | both are | when `first` is not satisfied |
| `first.Or(second)` | either is | when `first` is satisfied |
| `spec.Not()` | `spec` is not | |
| `AsyncSpec.All(a, b, c)` | every one is | at the first that is not satisfied |
| `AsyncSpec.AnyOf(a, b, c)` | at least one is | at the first that is satisfied |
| `sync.ToAsync()` | the ordinary specification is | |

```csharp
ISpecification<Customer> active = Spec.Where<Customer>(c => c.IsActive);

IAsyncSpecification<Customer> canOrder = AsyncSpec.All(active.ToAsync(), notBlocked, hasCredit);
IAsyncSpecification<Customer> needsReview = notBlocked.Not().Or(hasCredit.Not());
IAsyncSpecification<Customer> activeLast = notBlocked.And(active);
```

- `And` and `Or` on an asynchronous specification accept an asynchronous **or** an ordinary one as their argument.
- To put an ordinary specification *first*, convert it with `ToAsync()`. That is usually what you want, because the first operand decides whether the second one runs.
- The parts run one after another, never in parallel. Several lookups can therefore share one `DbContext`.

## Filtering and checking sequences

```csharp
await foreach (Customer customer in candidates.WhereAsync(canRegister, cancellationToken))
{
    Console.WriteLine(customer.Name);
}

bool all = await canRegister.IsSatisfiedByAllAsync(candidates, cancellationToken);
bool any = await canRegister.IsSatisfiedByAnyAsync(candidates, cancellationToken);
Console.WriteLine($"all: {all}, any: {any}");
```

```text
Nour
all: False, any: True
```

| Method | On | Result |
|--------|----|--------|
| `WhereAsync(spec, cancellationToken)` | `IEnumerable<T>` or `IAsyncEnumerable<T>` | `IAsyncEnumerable<T>` with the items that satisfy the specification |
| `IsSatisfiedByAllAsync(items, cancellationToken)` | an asynchronous specification | `true` when every item passes; stops at the first that does not |
| `IsSatisfiedByAnyAsync(items, cancellationToken)` | an asynchronous specification | `true` when at least one passes; stops at the first that does |

For an empty sequence, `IsSatisfiedByAllAsync` is `true` and `IsSatisfiedByAnyAsync` is `false`.

Items are checked one at a time, so 1,000 candidates mean up to 1,000 lookups. When the lookup is a database query, it is often better to load the needed values once and use an ordinary specification over them.

## Cancellation

The cancellation token you pass reaches every part of a composite. Specifications made with `AsyncSpec.Create` or `ToAsync` throw `OperationCanceledException` before they start when the token is already cancelled. In your own implementation, pass the token on to the calls you make.

## Specifications for a base type

`IAsyncSpecification<in T>` is contravariant. A specification for a base type can be used where one for a derived type is expected:

```csharp
IAsyncSpecification<Contact> reachable = AsyncSpec.Create<Contact>(contact => Task.FromResult(contact.Phone != null));
IAsyncSpecification<Supplier> supplierReachable = reachable;
```

## Edge cases and limits

- `AsyncSpec.All` and `AsyncSpec.AnyOf` throw `ArgumentException` for an empty list or a list that contains null. They copy the array, so changing it afterwards has no effect.
- A null specification, delegate or sequence throws `ArgumentNullException`. `WhereAsync` is an iterator, so it throws when you start to enumerate, not when you call it.
- An exception thrown by a check is passed on to the caller. It does not count as "not satisfied".
- Many databases allow one open reader per connection. Do not stream from a `DbContext` with `AsAsyncEnumerable()` into a `WhereAsync` whose specification queries the same context. Load the list first.
- A [policy](policies.md) accepts ordinary specifications only. Run asynchronous checks next to it.

## See also

- [Combining specifications](../core/combining.md): the operators for ordinary specifications.
- [Policies](policies.md): reporting every broken rule.
- [LINQ integration](../querying/linq.md): filtering sequences with ordinary specifications.
