---
title: "Upgrading from 2.x"
description: "What changes when you move from version 2 to version 3: breaking changes with code before and after, and behaviour to check."
---

Version 3 keeps the public API of 2.x. One constructor is gone, and everything else you call still exists with the same name. Most projects only need a supported target framework and a rebuild. The important part is **behaviour**: rules about time and rules with a switch now follow the clock and the switch. Read those two sections even if your project compiles.

## Checklist

1. Target `net8.0`, `net10.0` or `net11.0`.
2. Update the package and rebuild. Fix the [compiler errors and warnings](#changes-you-see-when-compiling).
3. Search for `InThePast`, `InTheFuture`, `Today`, `Within`, `WithinLastDays` and `WithinNextDays`. See [Relative times follow the clock](#relative-times-follow-the-clock).
4. Search for `OnlyWhen(`. See [OnlyWhen with a delegate](#onlywhen-with-a-delegate-is-read-every-time).
5. Run your tests, including those that check the text of `Explain()` or of generated SQL.

```bash
dotnet add package Masterly.Specification --version 3.0.0
```

## Changes you see when compiling

### Target frameworks

The package targets `net8.0`, `net10.0` and `net11.0`. `netstandard2.1` is no longer supported. Projects on older runtimes can stay on 2.x.

### Nullable annotations

The public API now says what can be null. A project with nullable reference types enabled may get new warnings, for example:

| Warning | Where | Fix |
|---------|-------|-----|
| CS8604 | passing a specification that may be null to `And`, `Or` and others | check it, or use `maybe.AsOptional()`, which turns null into "matches everything" |
| CS8602 | using `EvaluationDetail.ActualValue` without a null check | check it |
| CS8620 | a text test on a property declared `string?`, such as `Property<C>.For(c => c.Email).Contains("@")` | write the selector as `c => c.Email!` |

Warnings do not change what the code does.

### Removed: the `DateTimeOffsetSpecification<T>(T)` constructor

It only threw `NotImplementedException`, so no working code can depend on it. Use `Temporal<T>.For(x => x.SomeDateTimeOffset)`, or the constructor that takes a selector.

### New LINQ extension methods

`Where`, `Any`, `All` and `Count` now accept a specification directly, on `IQueryable<T>` and on `IEnumerable<T>`. Existing calls keep compiling. If you wrote extension methods with the same signatures yourself, the calls become ambiguous (CS0121). Delete yours.

### JetBrains.Annotations is gone

2.x brought the `JetBrains.Annotations` package into your project. If you use its attributes, add a reference to it yourself:

```bash
dotnet add package JetBrains.Annotations
```

### Builder calls that were ambiguous

`SpecificationBuilder<T>` now accepts instances of specification classes in `And`, `Or`, `AndNot` and `Xor`. In 2.x such a call was ambiguous and needed a cast, which you can remove.

## Changes in behaviour

### Relative times follow the clock

`InThePast()`, `InTheFuture()`, `Today()`, `Within()`, `WithinLastDays()` and `WithinNextDays()` used to store the current time when the specification was built. They now read the clock each time the specification is evaluated.

```csharp
using Masterly.Specification;

// 2.x: the current time was captured here
ISpecification<Order> overdue = Temporal<Order>.For(o => o.ShipBy).InThePast();
```

In 2.x, an `overdue` specification kept in a static field or a singleton answered for the moment the application started. In 3.x the same line always answers for now. Specifications that are built and used at once behave as before.

If you relied on a fixed moment, pass it explicitly:

```csharp
// 3.x: to keep a fixed moment, pass it yourself
DateTime startedAt = DateTime.UtcNow;
ISpecification<Order> overdueAtStart = Temporal<Order>.For(o => o.ShipBy).Before(startedAt);

// or pin any specification to an instant
ISpecification<Order> overdueOnFirstOfMay = Temporal<Order>.For(o => o.ShipBy).InThePast()
    .AsOf(new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero));
```

For tests, `Temporal<T>.For` now accepts a `TimeProvider`. See [Testing](../guides/testing.md).

### `OnlyWhen` with a delegate is read every time

`OnlyWhen(Func<bool>)` used to call the delegate once, when the rule was composed. It now calls it at each evaluation.

```csharp
// 2.x: the flag was read once, here
ISpecification<Customer> rule = Spec.Where<Customer>(c => c.Balance > 0).OnlyWhen(() => Flags.StrictMode);
```

In 2.x, a rule composed while the flag was `false` passed every object for ever. In 3.x it starts to apply when the flag changes. To decide once, pass a `bool`:

```csharp
// 3.x: pass the value to decide once, as before
ISpecification<Customer> rule = Spec.Where<Customer>(c => c.Balance > 0).OnlyWhen(Flags.StrictMode);
```

`SkipWhen(Func<bool>)` is new and works the same way.

### `WithinLastDays` excludes the future

`WithinLastDays(n)` now means "between `n` days ago and now". In 2.x it also matched every future date.

```csharp
ISpecification<Order> recent = Temporal<Order>.For(o => o.PlacedAt).WithinLastDays(7);
```

A date three days from now satisfied this rule in 2.x and no longer does. For the old meaning:

```csharp
// 3.x: keeps matching future dates, as WithinLastDays(7) did in 2.x
DateTime weekAgo = DateTime.UtcNow.AddDays(-7);
ISpecification<Order> sinceLastWeek = Temporal<Order>.For(o => o.PlacedAt).After(weekAgo);
```

### `Evaluate` stops where the expression stops

The diagnostic method `Evaluate(obj)` now short-circuits like the expression it explains.

```csharp
EvaluationResult result = Spec.Where<Customer>(c => c.Name != null && c.Name.Length > 3)
    .Evaluate(new Customer { Name = null });

foreach (EvaluationDetail detail in result.Details)
{
    Console.WriteLine(detail);
}
```

```text
Name != null: FAILED
```

In 2.x this threw `NullReferenceException`, because both sides were always evaluated. Conditions that are not reached are now missing from `Details`, so code that expects one detail per condition must be changed.

### Null arguments fail early

These now throw `ArgumentNullException` at the point of the mistake:

| Call | In 2.x |
|------|--------|
| `new ExpressionSpecification<T>(null)`, `Spec.Where<T>(null)` | failed with `NullReferenceException` when evaluated |
| `new AndSpecification<T>(a, null)`, the other operator classes, `new NotSpecification<T>(null)` | the same |
| `OnlyWhen`, `OrElse`, `Explain` and other extension methods with a null argument | returned null, or failed later |
| `Contains(null)`, `StartsWith(null)`, `EndsWith(null)` on a property | threw an unrelated `ArgumentException` |

### Other results that differ

These were errors in 2.x. Check them if you had a workaround.

| Rule | 2.x | 3.x |
|------|-----|-----|
| `GreaterThan`, `LessThan`, `InRange` and others on `string` properties | threw `InvalidOperationException` | compare the text. A null text never matches |
| `IsNull()`, `IsNotNull()` on a property that cannot be null | threw `ArgumentException` | never and always satisfied |
| `InYear(2024)` on the last fraction of a millisecond of the year | not matched | matched |
| `AtLeast`, `AtMost`, `Exactly` over children whose expression changes | kept using the first version | use the current one |

### The shape of some expressions

`All` and `AnyOf` now join their parts as a balanced tree: `(a || b) || (c || d)` instead of `((a || b) || c) || d`. The result and the order of evaluation are the same. Only tests that compare the expression's text, or the parentheses in generated SQL, can notice. `And` and `Or` are unchanged up to 1,000 operands of the same kind in a row.

An `array.Contains(x)` compiled with C# 14 or later is rewritten to the `Enumerable.Contains` form, so every version of Entity Framework Core can translate it.

## Optional: use what is new

Nothing here is required.

- **Delete your own caching.** `IsSatisfiedBy` now compiles the expression once and reuses it while the expression stays the same. `Cached()` is still the fastest choice in hot loops. See [Performance](../core/performance.md).
- **Pass specifications to LINQ directly.** `customers.Where(rule)` replaces `customers.Where(rule.ToExpression())`. See [LINQ](../querying/linq.md).
- **Use operators on interface variables:**

```csharp
// 2.x
ISpecification<Customer> both = Spec.Where<Customer>(c => c.Age >= 18).And(Spec.Where<Customer>(c => c.Balance > 0));

// 3.x, the same with C# 14 or later
ISpecification<Customer> same = Spec.Where<Customer>(c => c.Age >= 18) & Spec.Where<Customer>(c => c.Balance > 0);
```

- **Read the negated rule.** `NotSpecification<T>` exposes it as `Inner`.
- **Get IntelliSense texts.** The package now contains XML documentation.
- **Replace your own paging and repository code** with [query specifications](../querying/query-specifications.md) and [repositories](../querying/repositories.md), or use the new Entity Framework Core package. See [Entity Framework Core](../querying/entity-framework-core.md).

New features that have no counterpart in 2.x are listed in the [overview](../getting-started/overview.md).

## See also

- [Installation](../getting-started/installation.md): supported versions.
- [Troubleshooting](../guides/troubleshooting.md): error messages and fixes.
- [Dates and times](../conditions/dates-and-times.md): all relative-time methods.
