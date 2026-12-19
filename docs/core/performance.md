---
title: "Performance"
description: "How specifications are compiled and reused, and when to use Cached, Compile, Memoized and Instrumented."
---

A specification is compiled on first use and the compiled delegate is reused, so most code needs nothing from this page. The tools here are for hot loops, for expensive conditions and for measuring.

```csharp
using Masterly.Specification;

public class Item
{
    public string Name { get; set; } = "";
    public int Price { get; set; }
}

List<Item> items =
[
    new() { Name = "Anvil", Price = 120 },
    new() { Name = "Bolt", Price = 2 },
    new() { Name = "Axe", Price = 60 }
];

ISpecification<Item> expensive = Spec.Where<Item>(i => i.Price > 50);
CachedSpecification<Item> cached = expensive.Cached();

int count = items.Count(i => cached.IsSatisfiedBy(i));   // 2
```

A specification class works the same way:

```csharp
using System.Linq.Expressions;

public class ExpensiveItem(int above) : Specification<Item>
{
    public override Expression<Func<Item, bool>> ToExpression() => i => i.Price > above;
}
```

```csharp
CachedSpecification<Item> cachedClass = new ExpensiveItem(above: 50).Cached();

int same = items.Count(i => cachedClass.IsSatisfiedBy(i));   // 2
```

Keep the instance and reuse it. Each `new ExpensiveItem(50)` starts without a compiled delegate.

## Which one to use

| Situation | Use |
|-----------|-----|
| Normal checks and database queries | Nothing. `IsSatisfiedBy` already compiles once. |
| The same rule over many objects, and you still need a specification | [`Cached()`](#cached) |
| The same rule over many objects, and a `Func<T, bool>` is enough | [`Compile()`](#compile) |
| The same **object** is checked again and again by a slow rule | [`Memoized()`](#memoized) |
| You want to know how often a rule runs and how long it takes | [`Instrumented()`](#instrumented) |

These tools change in-memory evaluation only. They do not make a database query faster or slower: the provider still receives the expression.

## What happens by default

`IsSatisfiedBy` on any `Specification<T>` compiles the expression on first use. On every later call it builds the expression again with `ToExpression()`, compares it with the one it compiled, and reuses the delegate when the structure is the same. That is why a specification always follows its current state, as described in [Evaluating](evaluating.md#compiling-and-reuse).

Building and comparing is much cheaper than compiling, but not free. `Cached()` and `Compile()` skip it.

A specification you create inside a loop is compiled for each new object. Create it once, outside the loop or in a `static readonly` field.

## Cached

`Cached()` takes the expression once, compiles it on first use and reuses the delegate.

```csharp
ISpecification<Item> nameStartsWithA = Spec.Where<Item>(i => i.Name.StartsWith("A"));

CachedSpecification<Item> combined = expensive.And(nameStartsWithA).Cached();

List<Item> results = items.Where(combined).ToList();
Console.WriteLine(results.Count);                        // 2

Func<Item, bool> predicate = combined.CompiledPredicate;
Console.WriteLine(predicate(items[1]));                  // False
```

| Member | Purpose |
|--------|---------|
| `Cached()` | Wraps the specification. Called on a `CachedSpecification<T>`, it returns the same object. |
| `new CachedSpecification<T>(specification)` | The same through the constructor |
| `CompiledPredicate` | The compiled delegate, for APIs that take a `Func<T, bool>` |
| `IsSatisfiedBy`, `ToExpression` | Use the delegate and the expression taken when the object was created |

**`Cached()` freezes the structure of the expression.** Captured variables are still read live, but a rule that returns a different expression later is not followed:

```csharp
bool filterEnabled = true;
ISpecification<Item> switchable = expensive.OnlyWhen(() => filterEnabled);
CachedSpecification<Item> frozen = switchable.Cached();

filterEnabled = false;

bool live = switchable.IsSatisfiedBy(items[1]);    // true, the filter is off
bool snapshot = frozen.IsSatisfiedBy(items[1]);    // false, still the filter from before
```

`Trace`, `Describe` and the logic methods (`IsEquivalentTo`, `Entails`, `Simplify` and others) also describe the frozen expression. They show the names of the inner specification only while it still produces the same expression.

## Compile

`Compile()` returns a plain delegate and nothing else. It is the fastest form to call.

```csharp
Func<Item, bool> isExpensive = expensive.Compile();

int expensiveCount = items.Count(isExpensive);   // 2
```

Each call to `Compile()` compiles again, so keep the delegate. Like `Cached()`, it fixes the structure of the expression.

There is one difference from the other in-memory paths: `Compile()` compiles the expression exactly as it is. With `i.Tags.Contains("x")` and a null array, the delegate throws `ArgumentNullException`, where `IsSatisfiedBy` returns `false`.

## Memoized

`Memoized()` remembers the **result** for each object. Use it when the same instances are checked many times and the rule is slow, for example because it walks a large collection.

```csharp
int evaluations = 0;
InstrumentedSpecification<Item> counted = expensive.Instrumented((_, _, _) => evaluations++);

ISpecification<Item> memoized = counted.Memoized();

memoized.IsSatisfiedBy(items[0]);
memoized.IsSatisfiedBy(items[0]);

Console.WriteLine(evaluations);   // 1
```

How it behaves:

- Results are stored per object reference. Two equal objects are two entries.
- A stored result is never evaluated again. If you change the object afterwards, the old answer stays.
- An object seen for the first time is evaluated with the inner specification's `IsSatisfiedBy`, so a rule that changed in the meantime is followed for new objects.
- The cache does not keep objects alive. When an object is garbage collected, its entry goes away.
- `T` must be a reference type.
- A null object is passed to the inner specification and its result is not stored.

### Threads and nested rules

- When several threads ask about the same new object, they wait for a single computation.
- When a memoized rule asks another memoized rule on the same thread, the inner one computes without waiting. Memoized rules that call each other therefore cannot deadlock. Such a nested result may be computed more than once.
- A stored result is never replaced. An evaluation that finishes after another thread has stored a result returns the stored one.
- Memoized [scorecard](../rules/scorecards.md) thresholds can refer to each other in a cycle. A threshold that leaves out a criterion because of that cycle returns its result without storing it, so the answer does not depend on which threshold you asked first. The check is conservative: a nested result in a chain of memoized rules may also stay unstored, which only costs time. A result computed while another threshold's expression is being built is stored normally.

## Instrumented

`Instrumented()` counts and times every in-memory evaluation:

```csharp
InstrumentedSpecification<Item> measured = expensive.Instrumented();

foreach (Item item in items)
    measured.IsSatisfiedBy(item);

Console.WriteLine(measured.Statistics.Evaluations);                    // 3
Console.WriteLine(measured.Statistics.Satisfied);                      // 2
Console.WriteLine(measured.Statistics.SatisfactionRate.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));   // 0.667
```

To receive each evaluation as it happens, pass a callback with the object, the result and the time taken:

```csharp
// Write to your logger here
ISpecification<Item> logged = expensive.Instrumented((item, satisfied, elapsed) =>
    Console.WriteLine($"{item.Name}: {satisfied}"));

logged.IsSatisfiedBy(items[0]);
```

```text
Anvil: True
```

`Statistics` is a `SpecificationStatistics` object:

| Member | Value |
|--------|-------|
| `Evaluations` | Completed evaluations, without those that threw |
| `Satisfied`, `Unsatisfied` | How many of them were satisfied, or not |
| `Failures` | Evaluations that threw an exception. The exception still reaches the caller, and the callback is not called. |
| `SatisfactionRate` | `Satisfied / Evaluations`, from 0 to 1. Zero before the first evaluation. |
| `TotalTime`, `AverageTime` | `TimeSpan` values for completed evaluations |
| `Reset()` | Sets every counter back to zero |
| `ToString()` | All of it in one line, for logs |

The counters are thread-safe, and each property reads a consistent snapshot. Queries built from `ToExpression()` run in the provider and are not counted. You can also create the wrapper with `new InstrumentedSpecification<T>(specification, onEvaluated)`.

## Edge cases and limits

All methods on this page throw `ArgumentNullException` for a null specification.

### How compilation works

- Each compilation runs on its own short-lived thread with a large stack, never on the thread pool. A first evaluation works even when the pool is full, and on threads with a small stack, such as the 512 KB threads of 64-bit IIS.
- This applies to `IsSatisfiedBy`, `Cached()`, `Compile()`, the [time-travel](../explaining/time-travel.md) methods and the [counterfactual](../explaining/counterfactuals.md) searches.
- After the first compilation the delegate runs on the calling thread like any other method.

### Very large expressions

These points matter only when you build rules with thousands of conditions:

- The stack of the compiling thread is sized to the depth of the expression.
- An expression of more than 10,000 nodes, or one nested deeply enough to leave more than 10 values pending, is compiled in parts. Each generated method leaves at most 10 values pending. The evaluation order and the short-circuiting stay the same.
- Lambdas inside the expression, such as the predicate that [`ForAny`, `ForAll` and `ForNone`](../conditions/related-objects.md) pass to `Enumerable.Any` or `All`, are compiled in parts too, at any nesting depth.
- A quoted lambda, such as the predicate of a `Queryable` method, reaches the query provider exactly as written. A lambda inside a hand-built `Block` or `catch` is compiled whole.
- `Trace` and the counterfactual searches also handle a single comparison whose operand is thousands of levels deep. Shallow conditions are compiled in place, without an extra thread.
- For the stack a compiled chain uses when it runs, see [Very long chains](combining.md#very-long-chains). For long `Exactly`, `AtLeast` and `AtMost` lists, see [Counting](counting.md#very-long-lists).

## See also

- [Evaluating](evaluating.md): the default behaviour in detail
- [LINQ integration](../querying/linq.md): `Where(specification)` on lists uses these wrappers
- [Async specifications](../rules/async.md): for rules that call a database or a service
