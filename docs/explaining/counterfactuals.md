---
title: "Counterfactuals"
description: "Find the smallest changes that would make an object pass a specification, or make it fail."
---

[`Trace`](tracing.md) tells you why an object failed. `HowToSatisfy` tells you what would have to change for it to pass. It returns the smallest sets of member changes, best first. Each one has been checked against the specification before you see it.

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

Applicant teen = new() { Name = "Tom", Age = 16, Income = 42000m, Country = "US", Debt = 3000m };

CounterfactualResult result = new EligibleForLoan().HowToSatisfy(teen);

Console.WriteLine(result);

public class EligibleForLoan : Specification<Applicant>
{
    public override Expression<Func<Applicant, bool>> ToExpression() =>
        a => a.Age >= 18 && (a.Income >= 50000m || a.HasCoSigner) && (a.Country == "US" || a.Country == "CA");
}

public class Applicant
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Income { get; set; }
    public decimal Debt { get; set; }
    public bool HasCoSigner { get; set; }
    public string? Country { get; set; }
    public override string ToString() => Name;
}
```

```text
- Age: 16 -> 18, Income: 42000 -> 50000
- Age: 16 -> 18, HasCoSigner: false -> true
```

The search never changes your object. It runs in memory, so load the objects from the database first.

## Read the result

`CounterfactualResult`:

| Member | Meaning |
|---|---|
| `IsAlreadyAchieved` | The object already has the outcome, so there is nothing to change |
| `IsAchievable` | The outcome is already there, or at least one alternative was found |
| `Alternatives` | The `Counterfactual` objects: fewest changes first, then smallest changes |
| `Best` | The first alternative, or `null` |
| `IsExhaustive` | `false` when the search stopped before it had tried everything |
| `MaxChanges` | The largest number of members one alternative was allowed to change |
| `ToString()` | One line per alternative, or a sentence when there are none |

`Counterfactual`, one alternative:

| Member | Meaning |
|---|---|
| `Changes` | The `MemberChange` objects to apply together |
| `Satisfies` | The conditions that fail now and would hold afterwards |
| `Breaks` | The conditions that hold now and would fail afterwards |

`MemberChange`, one member:

| Member | Meaning |
|---|---|
| `Member` | The path, such as `Address.City` |
| `From`, `To` | The current and the proposed value |
| `IsExample` | `true` when `To` is only one of many values that would do, such as "anything but null" |

```csharp
Counterfactual best = result.Best!;

Console.WriteLine(string.Join("; ", best.Satisfies)); // Age >= 18; Income >= 50000

foreach (MemberChange change in best.Changes)
    Console.WriteLine($"{change.Member} from {change.From} to {change.To}");
```

```text
Age from 16 to 18
Income from 42000 to 50000
```

Every alternative is minimal: none contains all the changes of another one. `Breaks` is worth checking before you act on a suggestion. The specification tolerates those side effects, but you may not.

## Limit what may change

A suggestion only helps when someone can act on it. Options tell the search what may not change, or may only move one way:

```csharp
CounterfactualResult realistic = new EligibleForLoan().HowToSatisfy(teen, options => options
    .Freeze(a => a.Country)
    .OnlyIncrease(a => a.Age)
    .OnlyDecrease(a => a.Debt)
    .MaxChanges = 2);

Console.WriteLine(realistic.Alternatives.Count); // 2
```

| Option | Effect |
|---|---|
| `Freeze(member)` | Never proposes a change to the member |
| `OnlyIncrease(member)` | Only proposes values greater than the current one |
| `OnlyDecrease(member)` | Only proposes values smaller than the current one |
| `Consider(member, values)` | Also tries these values for the member |
| `MaxChanges` | The most members one alternative may change, from 1 to 6. The default is 3, or 1 for `NearMisses` |

The selector must read a property or field of the object, such as `a => a.Address.City`. Anything else throws `ArgumentException`. A `MaxChanges` outside 1 to 6 throws `ArgumentOutOfRangeException`.

### Supply values with Consider

The search takes its values from the specification. A condition on something computed, such as `Name.Length >= 5`, names no value for `Name`. Supply some:

```csharp
ISpecification<Applicant> longName = Spec.Where<Applicant>(a => a.Name.Length >= 5);

Console.WriteLine(longName.HowToSatisfy(teen)); // No change to at most 3 member(s) achieves the outcome.
Console.WriteLine(longName.HowToSatisfy(teen, o => o.Consider(a => a.Name, "Thomas", "Tommy"))); // - Name: "Tom" -> "Thomas"
```

## How to lose it

`HowToViolate` runs the search in the other direction. It shows how fragile a passing outcome is:

```csharp
Applicant approved = new() { Name = "Amy", Age = 30, Income = 50000m, Country = "CA" };

Console.WriteLine(new EligibleForLoan().HowToViolate(approved));
```

```text
- Age: 30 -> 17
- Income: 50000 -> 49999
- Country: "CA" -> "" (for example)
```

This applicant is one unit of income away from losing the loan.

## Near misses in a list

`NearMisses` finds the items that fail now but would pass after one change:

```csharp
Applicant[] applicants =
[
    approved,
    teen,
    new() { Name = "Ben", Age = 17, Income = 60000m, Country = "US" },
    new() { Name = "Eve", Age = 40, Income = 49000m, Country = "US" }
];

foreach (NearMiss<Applicant> miss in applicants.NearMisses(new EligibleForLoan()))
    Console.WriteLine(miss);
```

```text
Ben: Age: 17 -> 18
Eve: Income: 49000 -> 50000
```

Each `NearMiss<T>` has the `Item`, the full `Result` and the `Best` alternative. `NearMisses` takes the same options. Set `MaxChanges` to allow more than one change. Items are examined as you enumerate, and null items are skipped.

With a database, query a reasonable set of candidates first, then call `NearMisses` on the loaded list.

## Policies

`HowToComply` does the same search for a [policy](../rules/policies.md). It looks for changes that satisfy every rule of `Error` severity:

```csharp
Policy<Applicant> lending = new Policy<Applicant>("Lending")
    .Require(a => a.Age >= 18, "Applicant must be 18 or older")
    .Require(a => a.Debt < 1000m, "Debt must be under 1000");

Console.WriteLine(lending.HowToComply(teen)); // - Age: 16 -> 18, Debt: 3000 -> 999
```

## Where the values come from

For each member the search tries:

| Source | Example |
|---|---|
| The constants it is compared with, and the values on either side | `Age >= 18` offers 17, 18 and 19 |
| The elements of a collection it is looked up in | `countries.Contains(a.Country)` offers each country |
| The current value of a member it is compared with, and its neighbours | `Spent <= Budget` can move either one |
| The values tried for that other member, unless it is frozen | See [Members compared with each other](#members-compared-with-each-other) |
| Both values of a `bool`, every value of an enum | `HasCoSigner` offers `true` |
| An example for "not null" | `""` for a string |
| The values from `Consider` | See above |

### The value next to a threshold

How far "either side" is depends on the type and on how the constant is written:

| Type | Step |
|---|---|
| Integers, including `Int128` and `UInt128` | 1 |
| `decimal` | One unit of the last written digit: `50000.50m` offers `50000.51` |
| `double`, `float` | One unit of the last written digit: `0.5` offers `0.6`. The next representable value when that step is too small to change the number |
| `Half` | The next representable value |
| `char` | The next character |
| `DateTime`, `DateTimeOffset` | A day at midnight, otherwise a second, or a tick when the value has a fraction of a second |
| `DateOnly` | A day |
| `TimeOnly`, `TimeSpan` | A second, or a tick when the value has a fraction of a second |

`float` thresholds are stepped at `float` precision. A `float` member compared with a `double` constant that has no exact `float` value is offered the nearest `float` and the one on each side of it. Nullable members, such as `Int128?`, are stepped in the same way.

### Members compared with each other

When two members are compared, either one can move, and both can move together:

```csharp
ISpecification<Span> growing = Spec.Where<Span>(s => s.High > s.Low && s.Low >= 10);

Console.WriteLine(growing.HowToSatisfy(new Span { High = 5, Low = 3 })); // - High: 5 -> 11, Low: 3 -> 10

public class Span
{
    public int Low { get; set; }
    public int Mid { get; set; }
    public int High { get; set; }
}
```

In a chain of comparisons, a value is passed one member further for each change allowed beyond one. With the default of three changes, a bound on one end can move the whole chain:

```csharp
ISpecification<Span> ordered = Spec.Where<Span>(s => s.High > s.Mid && s.Mid > s.Low && s.Low >= 10);

Console.WriteLine(ordered.HowToSatisfy(new Span { High = 5, Mid = 3, Low = 1 })); // - High: 5 -> 12, Mid: 3 -> 11, Low: 1 -> 10
```

- A chain that starts at a member that stays put, because its condition already holds or because it is frozen, is followed in the same way.
- A value is never passed back to the member it came from.
- With `MaxChanges` of 1, and so in `NearMisses` by default, nothing is passed along.

### Members of different types

Members of different types can be compared, such as an `int` with an `Int128`, or a `DateTime` with a `DateTimeOffset`. Either one can be the member that changes, and the wider side can also be a captured value.

- Values are converted the way the comparison converts them.
- A wider value is offered to a narrower member only when it fits exactly. `Int128.MaxValue` is never offered to an `int`.
- A `DateTimeOffset` is offered to a `DateTime` member as its UTC time.
- When two members of the same type are both converted for the comparison, and the converted value cannot be turned back into the member's type, the other member's own value is offered.

## Objects inside the object

Paths such as `Address.City` are members like any other. Two rules apply when the object that holds them can change as well:

- A change to a member applies to everything read through it. Replacing `Tier` changes `Tier.MinSpend` too.
- An alternative never changes a member together with its own parent. The parent is replaced as a whole, and the members compared with the child are moved to fit.

```csharp
Tier silver = new("Silver", 100), gold = new("Gold", 1000);
Member member = new() { Tier = silver, Spend = 150 };

ISpecification<Member> goldMember = Spec.Where<Member>(m => m.Tier == gold && m.Tier.MinSpend <= m.Spend);

Console.WriteLine(goldMember.HowToSatisfy(member)); // - Tier: Silver -> Gold, Spend: 150 -> 1000

public class Member
{
    public required Tier Tier { get; set; }
    public int Spend { get; set; }
}

public sealed class Tier(string name, int minSpend)
{
    public int MinSpend { get; } = minSpend;
    public override string ToString() => name;
}
```

`Consider` works for such an object too, also when the rule reads it only through its properties. The search then tries swapping the whole object:

```csharp
ISpecification<Member> highTier = Spec.Where<Member>(m => m.Tier.MinSpend >= 500);

Console.WriteLine(highTier.HowToSatisfy(member, o => o.Freeze(m => m.Tier.MinSpend).Consider(m => m.Tier, gold))); // - Tier: Silver -> Gold
```

A considered parent also supplies values to the members compared with its children. This does not happen when the parent is frozen.

## Edge cases and limits

- **Not found is not impossible.** An empty result means that no combination of the tried values works, with at most `MaxChanges` changes. Add values with `Consider`, or raise `MaxChanges`.
- **Budget.** A search stops after two million evaluations. `IsExhaustive` is then `false`. It is also `false` when a member had more than 48 candidate values, or a collection had more than 32 items. Values passed along a chain are dropped first, so the member's own constants and the current values of the members it is compared with are always tried.
- **The clock.** Every clock the specification reads is frozen when the search starts. `InTheFuture()` gets a change just past that moment.
- **Null collections.** A null array or string read with `Contains` or `SequenceEqual` counts as empty, as it does in `IsSatisfiedBy`.
- **Casts.** Members read through a cast of the object, as in a specification on an interface, are searched like any other.
- **Deep specifications.** The search works at any depth and never waits on the thread pool.
- A null specification, object, list or policy throws `ArgumentNullException`.

## See also

- [Tracing](tracing.md)
- [Policies](../rules/policies.md)
- [Testing](../guides/testing.md): check a rule's exact boundaries with `HowToViolate`.
