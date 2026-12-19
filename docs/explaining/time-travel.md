---
title: "Time travel"
description: "Ask a rule that reads the clock about any other moment, find out when its outcome changes, and query for what is about to change."
---

A rule such as "the subscription is active" gives a different answer tomorrow. Time travel lets you ask the same rule about any moment. You write "active" once, and questions such as "who is about to lapse?" need no second rule.

```csharp
using Masterly.Specification;

ISpecification<Subscription> active = Spec.Where<Subscription>(
    s => s.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < s.EndsAt);

Subscription spring = new()
{
    Name = "Spring",
    StartsAt = new DateTime(2026, 3, 1),
    EndsAt = new DateTime(2026, 6, 1)
};

DateTimeOffset firstOfApril = new(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);

Console.WriteLine(active.IsTimeDependent); // true
Console.WriteLine(active.AsOf(firstOfApril).IsSatisfiedBy(spring)); // true
Console.WriteLine(active.AsOf(firstOfApril.AddMonths(3)).IsSatisfiedBy(spring)); // false

public class Subscription
{
    public string Name { get; set; } = "";
    public DateTime StartsAt { get; set; }
    public DateTime EndsAt { get; set; }
    public override string ToString() => Name;
}
```

The same rule as a class. Every member on this page works on it too:

```csharp
using System.Linq.Expressions;

public class ActiveSubscription : Specification<Subscription>
{
    public override Expression<Func<Subscription, bool>> ToExpression() =>
        s => s.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < s.EndsAt;
}
```

```csharp
Console.WriteLine(new ActiveSubscription().AsOf(firstOfApril).IsSatisfiedBy(spring)); // true
```

## Which clocks are moved

All the clocks a specification reads are moved together:

- the clock of [`Temporal<T>`](../conditions/dates-and-times.md) conditions, whether it is the system clock or your own `TimeProvider`
- `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now` and `DateTimeOffset.UtcNow`, written directly in the lambda

A clock that is read anywhere else is not seen: inside a method you call, inside a delegate, or in a variable that was set when the rule was built. `IsTimeDependent` tells you whether the specification reads a clock that can be moved. It is an extension property, so it needs C# 14 or later.

Local conditions such as `Today()` follow the time zone of the clock they were built with.

## Move a specification

| Member | Returns a specification for |
|---|---|
| `AsOf(instant)` | The rule at a fixed moment |
| `Shifted(offset)` | The rule as it will read `offset` from now. It keeps following the clock. A negative offset looks back |
| `Entering(within)` | Objects that do not match now but will at the end of the window |
| `Leaving(within)` | Objects that match now but will not at the end of the window |

All four return ordinary specifications. You can combine them, name them and use them in a query.

They can be stacked. `active.Shifted(TimeSpan.FromDays(7)).AsOf(t)` reads the rule at `t` plus seven days, and `Entering`, `Leaving`, `Timeline` and `NextChange` respect a shift as well. A specification fixed with `AsOf` is no longer time-dependent. A later `AsOf`, `Shifted` or `Timeline` leaves its moment where it is.

## Query for what is about to change

```csharp
// db is an Entity Framework Core context with a Subscriptions set, clock is a TimeProvider
ISpecification<Subscription> live = Temporal<Subscription>.For(s => s.StartsAt, clock).InThePast()
    .And(Temporal<Subscription>.For(s => s.EndsAt, clock).InTheFuture());

IQueryable<Subscription> lapsing = db.Subscriptions.Where(live.Leaving(TimeSpan.FromDays(7)));
IQueryable<Subscription> starting = db.Subscriptions.Where(live.Entering(TimeSpan.FromDays(7)));

Console.WriteLine(lapsing.Select(s => s.Name).ToQueryString());
```

```sql
.param set @CurrentUtc '2026-05-28 00:00:00'
.param set @CurrentUtc1 '2026-05-28 00:00:00'
.param set @CurrentUtc2 '2026-06-04 00:00:00'
.param set @CurrentUtc3 '2026-06-04 00:00:00'

SELECT "s"."Name"
FROM "Subscriptions" AS "s"
WHERE "s"."StartsAt" < @CurrentUtc AND "s"."EndsAt" > @CurrentUtc1 AND ("s"."StartsAt" >= @CurrentUtc2 OR "s"."EndsAt" <= @CurrentUtc3)
```

The moved clock reaches the database as a parameter.

> **Note:** Entity Framework Core translates `DateTime.UtcNow` in a lambda to the *database server's* clock. The moved half of `Entering` and `Leaving` uses your application's clock. Use `Temporal<T>` conditions, as above, when the two must agree exactly.

`Entering` and `Leaving` compare the two ends of the window. An object that starts and stops matching inside the window is in neither.

## When does it change for one object?

`Timeline` computes when an object satisfies the rule between two moments. Every change is located to the tick.

```csharp
DateTimeOffset newYear = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

SpecificationTimeline timeline = active.Timeline(spring, from: newYear, to: newYear.AddYears(1));

Console.WriteLine(timeline);
Console.WriteLine(timeline.SatisfiedDuration.TotalDays);
```

```text
[2026-01-01T00:00:00.0000000+00:00, 2026-03-01T00:00:00.0000000+00:00) not satisfied
[2026-03-01T00:00:00.0000000+00:00, 2026-06-01T00:00:00.0000000+00:00) satisfied
[2026-06-01T00:00:00.0000000+00:00, 2027-01-01T00:00:00.0000000+00:00) not satisfied
92
```

`SpecificationTimeline`:

| Member | Meaning |
|---|---|
| `From`, `To` | The window. `To` is not part of it |
| `Intervals` | Every `TimelineInterval`: `Start`, `End`, `IsSatisfied`, `Duration`. `End` is not part of the interval |
| `SatisfiedIntervals` | Only the intervals in which the rule holds |
| `SatisfiedDuration` | Their total length |
| `Changes` | Every `TimeChange`: `At`, the first instant of the new outcome, and `BecomesSatisfied` |
| `IsSatisfiedAt(instant)` | The outcome at one moment. Throws `ArgumentOutOfRangeException` outside the window |
| `IsAlwaysSatisfied`, `IsNeverSatisfied` | The rule holds throughout the window, or at no point of it |

Recurring conditions give one interval per occurrence:

```csharp
ISpecification<Subscription> officeHours = Spec.Where<Subscription>(
    s => DateTime.UtcNow.Hour >= 9 && DateTime.UtcNow.Hour < 17);

SpecificationTimeline week = officeHours.Timeline(spring, newYear, newYear.AddDays(7));

Console.WriteLine(week.SatisfiedIntervals.Count()); // 7
Console.WriteLine(week.SatisfiedDuration.TotalHours); // 56
```

## What changes next?

`NextChange` returns the next `TimeChange` for one object, or `null` when nothing changes in that time. `UpcomingChanges` does it for a list, soonest first:

```csharp
using Microsoft.Extensions.Time.Testing;

FakeTimeProvider may = new(new DateTimeOffset(2026, 5, 15, 0, 0, 0, TimeSpan.Zero));

Subscription summer = new() { Name = "Summer", StartsAt = new DateTime(2026, 6, 1), EndsAt = new DateTime(2026, 9, 1) };
ISpecification<Subscription> started = Temporal<Subscription>.For(s => s.StartsAt, may).InThePast();

Console.WriteLine(started.NextChange(summer, within: TimeSpan.FromDays(30)));

Subscription[] subscriptions = [summer, spring];
foreach (UpcomingChange<Subscription> upcoming in subscriptions.UpcomingChanges(active, TimeSpan.FromDays(30), may))
    Console.WriteLine(upcoming);
```

```text
2026-06-01T00:00:00.0000001+00:00: becomes satisfied
Summer: 2026-06-01T00:00:00.0000000+00:00: becomes satisfied
Spring: 2026-06-01T00:00:00.0000000+00:00: stops being satisfied
```

The first change is one tick after midnight because `InThePast` is strict: at midnight itself the start is not yet in the past.

Each `UpcomingChange<T>` has the `Item` and its `Change`. Null items are skipped.

### What "now" is

The search starts at "now", which is the first of these that applies:

1. the `TimeProvider` you pass as the last argument
2. the clock the specification's temporal conditions were built with
3. the system clock

For a specification moved with `Shifted`, `Entering` or `Leaving`, "now" is still the unshifted clock. The shift moves the question, not the start of the search.

## How precise is a timeline?

The window is sampled, and every change found is then located exactly. By default it is sampled about once an hour, at least 1,024 and at most 65,536 times. Pass `resolution` to `Timeline` to choose the step.

Sampling alone could miss a short period. So each comparison that reads the clock is also sampled on its own. A ten-minute window inside a year is found, because each of its two ends is a comparison that changes once.

### Comparisons inside collections

Clock comparisons inside collection methods are covered too, as in `r.Bookings.Any(b => b.StartsAt <= DateTime.UtcNow && DateTime.UtcNow < b.EndsAt)`, or with `ForAny`:

| Situation | What is sampled |
|---|---|
| A comparison inside `Any`, `All`, `ForAny`, `List<T>.Exists`, `List<T>.TrueForAll`, `Array.Exists` or `Array.TrueForAll` | Once for each of the first 64 elements |
| Nested collection methods, such as `Rooms.Any(r => r.Bookings.Any(...))` | The first 64 combinations of elements |
| A comparison with an aggregate or a lookup, such as `DateTime.UtcNow < x.Bookings.Max(b => b.EndsAt)` | Once |
| A comparison that does not read the element | Once |

The 64 are counted as distinct elements per collection. Objects are told apart by reference, so two unsaved entities that both have `Id` 0 count as two. Values and strings are compared by value. The collection may be built with `Where`, `Select` or `SelectMany`. A collection that does not read the clock is read once.

### Collections that are filtered by the clock

In `x.Bookings.Where(b => b.StartsAt <= DateTime.UtcNow).Any(...)` the collection itself changes over time. It is read at the start and at the end of the window, and the first 64 distinct elements of both readings are sampled.

For collections built with the methods below, the first 64 elements of the source are sampled as well. An element that enters and leaves the collection inside the window is then found:

- `Where`, `OrderBy`, `ThenBy`, `Reverse`, and the `Skip`, `Take`, `Distinct`, `Except` and `Intersect` families
- `ToList`, `ToArray`
- `Concat` and `Union`, for both operands
- `Append`, `Prepend` and `DefaultIfEmpty`, with the element they add
- `Select` and `SelectMany` over such a collection, including a clock filter inside the `SelectMany` lambda

An element for which a selector throws, or for which a `SelectMany` selector returns null, adds nothing. The others are still sampled.

### What can be missed

- One comparison that changes twice within a sampling step. Choose a smaller `resolution`.
- A window shorter than the step that is caused by elements beyond the first 64.
- An element that enters and leaves a clock-filtered collection strictly inside the window, when the collection is built in any other way, such as `GroupBy`, `List<T>.FindAll` or a conditional.
- A clock read by a selector that is passed to `SelectMany` as a delegate variable. It is not moved and keeps reading the real time.

## Edge cases and limits

- `AsOf`, `Shifted`, `Entering` and `Leaving` read the original specification each time they are evaluated. A rule with `OnlyWhen(() => flag)` is followed when the flag changes. While the expression stays the same, the compiled delegate is reused.
- `AsOf` on a specification that reads no clock returns an equivalent specification, not the same instance. The timeline of such a specification has one interval.
- `AsOf` and `Shifted` work on the expression, so names inside the specification are lost. Name the result.
- `Timeline`, `NextChange` and `UpcomingChanges` run in memory. The object is not changed.
- A null array or string read with `Contains` or `SequenceEqual` counts as empty, as it does in `IsSatisfiedBy`. A database provider is still given the plain call.
- Very large specifications work, and never wait on the thread pool.
- `within` and `resolution` must be positive, otherwise `ArgumentOutOfRangeException` is thrown. `Timeline` throws `ArgumentException` when `to` is not after `from`. A null specification, object or list throws `ArgumentNullException`.

## See also

- [Dates and times](../conditions/dates-and-times.md)
- [Testing](../guides/testing.md)
- [Entity Framework Core](../querying/entity-framework-core.md)
