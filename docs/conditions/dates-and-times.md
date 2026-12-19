---
title: "Dates and times"
description: "Filter by dates, calendar periods and time relative to now with Temporal<T>, on a clock you can control."
---

`Temporal<T>.For(...)` builds specifications on a date property: before or after a date, in a month, on a weekend, in the last seven days. Conditions relative to "now" read the clock each time they run, so a specification you build once stays correct, and you can replace the clock in tests.

```csharp
using Masterly.Specification;

Event meetup = new()
{
    Name = "Meetup",
    StartsAt = new DateTime(2025, 6, 14, 18, 30, 0),   // a Saturday
    EndsAt = new DateTime(2025, 6, 14, 21, 0, 0),
    Day = new DateOnly(2025, 6, 14),
    PublishedAt = new DateTimeOffset(2025, 5, 1, 9, 0, 0, TimeSpan.Zero)
};

ISpecification<Event> inJune = Temporal<Event>.For(e => e.StartsAt).InMonth(2025, 6);
ISpecification<Event> atWeekend = Temporal<Event>.For(e => e.StartsAt).OnWeekend();

Console.WriteLine(inJune.And(atWeekend).IsSatisfiedBy(meetup)); // true

public class Event
{
    public string Name { get; set; } = "";
    public DateTime StartsAt { get; set; }
    public DateTime? EndsAt { get; set; }
    public DateOnly Day { get; set; }
    public DateTimeOffset PublishedAt { get; set; }
}
```

`For` returns a builder, not a specification. Every method on the builder returns an ordinary `ISpecification<T>`, which you combine, name and query with like any other.

## In a specification class

Keep the condition in a field and take the clock as an optional constructor parameter, so tests can pass their own:

```csharp
using System.Linq.Expressions;

public class UpcomingEvent(TimeProvider? clock = null) : Specification<Event>
{
    private readonly ISpecification<Event> _rule = Temporal<Event>.For(e => e.StartsAt, clock).WithinNextDays(7);

    public override Expression<Func<Event, bool>> ToExpression() => _rule.ToExpression();
}
```

```csharp
bool soon = new UpcomingEvent().IsSatisfiedBy(meetup);   // false, the meetup is over
```

You can also write the lambda yourself. `DateTime.UtcNow` inside it is read on every evaluation, and [time travel](../explaining/time-travel.md) understands it:

```csharp
public class PastEvent : Specification<Event>
{
    public override Expression<Func<Event, bool>> ToExpression() => e => e.StartsAt < DateTime.UtcNow;
}
```

```csharp
bool over = new PastEvent().IsSatisfiedBy(meetup);   // true
```

## Pick the builder by property type

The type of the property decides which builder you get:

| Property type | Builder | What it offers |
|---|---|---|
| `DateTime` | `TemporalSpecification<T>` | Everything on this page except `On` |
| `DateTime?` | `NullableTemporalSpecification<T>` | `HasValue`, `IsNull`, `HasValueAnd` |
| `DateTimeOffset` | `DateTimeOffsetSpecification<T>` | Comparisons and relative time |
| `DateOnly` | `DateOnlySpecification<T>` | Comparisons, calendar periods, today |

## Compare with a fixed date

| Method | `DateTime` | `DateTimeOffset` | `DateOnly` | Matches |
|---|---|---|---|---|
| `Before(date)` | yes | yes | yes | strictly earlier |
| `After(date)` | yes | yes | yes | strictly later |
| `OnOrBefore(date)` | yes | no | yes | earlier or equal |
| `OnOrAfter(date)` | yes | no | yes | later or equal |
| `On(date)` | no | no | yes | exactly that date |
| `Between(start, end)` | yes | yes | yes | from `start` to `end`, both included |

```csharp
ISpecification<Event> firstHalf = Temporal<Event>.For(e => e.Day)
    .Between(new DateOnly(2025, 1, 1), new DateOnly(2025, 6, 30));

ISpecification<Event> fromJune = Temporal<Event>.For(e => e.StartsAt)
    .OnOrAfter(new DateTime(2025, 6, 1));

Console.WriteLine(firstHalf.IsSatisfiedBy(meetup)); // true
Console.WriteLine(fromJune.IsSatisfiedBy(meetup)); // true
Console.WriteLine(Temporal<Event>.For(e => e.Day).On(new DateOnly(2025, 6, 15)).IsSatisfiedBy(meetup)); // false
```

> **Note:** The date you pass is an ordinary value, read once. `After(DateTime.UtcNow)` compares with the moment the specification was built, for as long as it lives. Use `InTheFuture()` when you mean "now".

## Calendar periods

These work on `DateTime` and `DateOnly` properties.

| Method | Matches |
|---|---|
| `InYear(2025)` | any moment of that year |
| `InMonth(2025, 6)` | any moment of that month |
| `OnDayOfWeek(DayOfWeek.Monday)` | that day of the week |
| `OnWeekend()` | Saturday or Sunday |
| `OnWeekday()` | Monday to Friday |

`InYear` and `InMonth` become a range comparison, so a database can use an index on the column.

## Time of day

`TimeBetween(start, end)` checks the time part of a `DateTime` property. Both ends are included.

```csharp
ISpecification<Event> evening = Temporal<Event>.For(e => e.StartsAt)
    .TimeBetween(TimeSpan.FromHours(18), TimeSpan.FromHours(23));

Console.WriteLine(evening.IsSatisfiedBy(meetup)); // true
```

A range that crosses midnight matches nothing, because no time is both after 22:00 and before 06:00. Join two ranges with `Or` instead:

```csharp
TemporalSpecification<Event> starts = Temporal<Event>.For(e => e.StartsAt);

ISpecification<Event> overnight = starts.TimeBetween(TimeSpan.FromHours(22), new TimeSpan(23, 59, 59))
    .Or(starts.TimeBetween(TimeSpan.Zero, TimeSpan.FromHours(6)));

Console.WriteLine(overnight.IsSatisfiedBy(meetup)); // false
```

## Relative to now

| Method | `DateTime` | `DateTimeOffset` | `DateOnly` | Matches |
|---|---|---|---|---|
| `InThePast()` | yes | yes | yes | before now (`DateOnly`: before today) |
| `InTheFuture()` | yes | yes | yes | after now (`DateOnly`: after today) |
| `Today()` | yes | no | yes | any moment of the current local day |
| `WithinLast(duration)` | yes | yes | no | after `now - duration`, up to and including now |
| `WithinNext(duration)` | yes | yes | no | after now, and before `now + duration` |
| `WithinLastDays(days)` | yes | no | no | same as `WithinLast(TimeSpan.FromDays(days))` |
| `WithinNextDays(days)` | yes | no | no | same as `WithinNext(TimeSpan.FromDays(days))` |
| `Within(duration)` | yes | no | no | from `now - duration` to `now + duration`, both included |
| `OlderThan(age)` | yes | yes | no | strictly before `now - age` |

```csharp
ISpecification<Event> upcoming = Temporal<Event>.For(e => e.StartsAt).WithinNext(TimeSpan.FromDays(7));
ISpecification<Event> justPublished = Temporal<Event>.For(e => e.PublishedAt).WithinLast(TimeSpan.FromHours(24));
ISpecification<Event> stale = Temporal<Event>.For(e => e.StartsAt).OlderThan(TimeSpan.FromDays(90));
```

The clock is read every time the specification is evaluated or turned into a query. You can keep such a specification in a static field or a singleton, and it follows the current time.

### Control the clock

Pass a `TimeProvider` as the second argument of `For`. In tests, use `FakeTimeProvider` from the `Microsoft.Extensions.TimeProvider.Testing` package:

```csharp
using Microsoft.Extensions.Time.Testing;

FakeTimeProvider clock = new(new DateTimeOffset(2025, 6, 14, 12, 0, 0, TimeSpan.Zero));

ISpecification<Event> started = Temporal<Event>.For(e => e.StartsAt, clock).InThePast();

Console.WriteLine(started.IsSatisfiedBy(meetup)); // false

clock.Advance(TimeSpan.FromDays(1)); // the same specification sees the new time

Console.WriteLine(started.IsSatisfiedBy(meetup)); // true
```

Passing `null` uses the system clock, the same as leaving the argument out.

### UTC or local

- `InThePast`, `InTheFuture`, `Within`, `WithinLast`, `WithinNext` and `OlderThan` on a `DateTime` property compare with the **UTC** time. Store UTC values in those properties. The comparison does not look at `DateTime.Kind`.
- The same methods on a `DateTimeOffset` property compare instants, so the offset does not matter.
- `Today()`, and everything relative on a `DateOnly` property, uses the **local** date of the clock: `TimeProvider.LocalTimeZone`, or the machine's time zone for the system clock.

## Nullable dates

A `DateTime?` property has its own builder. `HasValueAnd` checks for a value first, then applies the conditions of the `DateTime` builder to it:

```csharp
NullableTemporalSpecification<Event> ends = Temporal<Event>.For(e => e.EndsAt, clock);

ISpecification<Event> finished = ends.HasValueAnd(end => end.InThePast());
ISpecification<Event> openEnded = ends.IsNull();

Console.WriteLine(finished.IsSatisfiedBy(meetup)); // true
Console.WriteLine(openEnded.IsSatisfiedBy(meetup)); // false
Console.WriteLine(ends.HasValue().IsSatisfiedBy(meetup)); // true
```

The time provider you give to `For` is passed on to the inner builder.

There is no builder for `DateTimeOffset?` and `DateOnly?`. Check for null first, then select the value:

```csharp
ISpecification<Invitation> answered = Spec.Where<Invitation>(i => i.AnsweredAt != null)
    .And(Temporal<Invitation>.For(i => i.AnsweredAt!.Value).InThePast());

Console.WriteLine(answered.IsSatisfiedBy(new Invitation())); // false

public class Invitation
{
    public DateTimeOffset? AnsweredAt { get; set; }
}
```

## In a database query

The specifications translate to SQL. The current time, and the edges computed from it, are sent as parameters, so the database compares with your application's clock and can reuse the query plan:

```csharp
// db is an Entity Framework Core context with an Events set.
// The clock now reads 15 June 2025, 12:00 UTC.
ISpecification<Event> recent = Temporal<Event>.For(e => e.StartsAt, clock).WithinLastDays(7);

Console.WriteLine(db.Events.Where(recent).Select(e => e.Name).ToQueryString());
```

```sql
.param set @Add '2025-06-08 12:00:00'
.param set @CurrentUtc '2025-06-15 12:00:00'

SELECT "e"."Name"
FROM "Events" AS "e"
WHERE "e"."StartsAt" > @Add AND "e"."StartsAt" <= @CurrentUtc
```

Some conditions depend on what the provider can translate. With Entity Framework Core 10:

| Condition | SQLite | SQL Server |
|---|---|---|
| Comparisons, `InYear`, `InMonth`, relative time on `DateTime` and `DateOnly` | yes | yes |
| `OnDayOfWeek`, `OnWeekend`, `OnWeekday` | yes | no |
| `TimeBetween` | no | yes |
| Ordering comparisons on `DateTimeOffset` | no | yes |

Where the answer is "no", the query fails with Entity Framework's "could not be translated" error. The same condition still works in memory.

## Edge cases and limits

- `InYear(9999)` and `InMonth(9999, 12)` throw `ArgumentOutOfRangeException` on a `DateTime` property, because the end of the period is computed from the start of the next one. On a `DateOnly` property only `InMonth(9999, 12)` does. An impossible month or year throws the same exception.
- Durations are not validated. A negative duration gives a condition that matches nothing (`WithinLast`, `WithinNext`, `Within`) or one that looks into the future (`OlderThan`).
- You can create the builder classes directly, for example `new TemporalSpecification<Event>(e => e.StartsAt, clock)`. `Temporal<T>.For` does exactly that. A null selector throws `ArgumentNullException`.
- `Simplify()`, `Describe()` and the other features that show or compare a specification read the clock once and work with that snapshot.

## See also

- [Time travel](../explaining/time-travel.md): ask the same rule about another moment, or find who is about to start or stop matching it.
- [Properties](properties.md): conditions on numbers, strings and collections.
- [Testing](../guides/testing.md): testing rules that read the clock.
