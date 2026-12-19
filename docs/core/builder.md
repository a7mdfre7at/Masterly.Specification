---
title: "Fluent builder"
description: "Build a specification step by step with Spec.For, including groups, negation and existing specifications."
---

`Spec.For<T>()` starts a builder that collects conditions in one chain. Use it when a rule has several conditions and a class would be too much, or when you add conditions one at a time depending on input.

```csharp
using Masterly.Specification;

public class User
{
    public string Email { get; set; } = "";
    public int Age { get; set; }
    public bool IsActive { get; set; }
    public bool IsBanned { get; set; }
}

ISpecification<User> activeAdult = Spec.For<User>()
    .Where(u => u.Age >= 18)
    .And(u => u.IsActive)
    .Build();

User lina = new() { Email = "lina@example.com", Age = 29, IsActive = true };
Console.WriteLine(activeAdult.IsSatisfiedBy(lina));   // True
```

For a single condition you do not need the builder. `Spec.Where<User>(u => u.Age >= 18)` returns the specification directly.

## The same rule as a class

When the rule is fixed and has a name, a class says the same:

```csharp
using System.Linq.Expressions;

public class ActiveAdult : Specification<User>
{
    public override Expression<Func<User, bool>> ToExpression() => u => u.Age >= 18 && u.IsActive;
}
```

```csharp
Console.WriteLine(new ActiveAdult().IsSatisfiedBy(lina));              // True
Console.WriteLine(new ActiveAdult().IsEquivalentTo(activeAdult));      // True
```

A class can also use the builder inside. This one is a search form: each input is optional, and the builder adds only the conditions that were filled in.

```csharp
public class UserSearch : Specification<User>
{
    private readonly ISpecification<User> _filter;

    public UserSearch(int? minimumAge = null, string? emailPart = null, bool activeOnly = false)
    {
        SpecificationBuilder<User> builder = Spec.For<User>();

        if (minimumAge is int age)
            builder.Where(u => u.Age >= age);

        if (emailPart is not null)
            builder.Where(u => u.Email.Contains(emailPart));

        if (activeOnly)
            builder.Where(u => u.IsActive);

        _filter = builder.Build();
    }

    public override Expression<Func<User, bool>> ToExpression() => _filter.ToExpression();
}
```

```csharp
UserSearch form = new(minimumAge: 21, activeOnly: true);

Console.WriteLine(form.Describe());            // "Age >= 21 AND IsActive"
Console.WriteLine(form.IsSatisfiedBy(lina));   // True
```

Build the rule in the constructor, not in `ToExpression()`, so that it is [compiled once](defining-specifications.md#a-class-around-a-fluent-condition).

## Methods

Every method returns the same builder, so you can chain them.

| Method | Effect | Accepts |
|--------|--------|---------|
| `Where` | Starts the rule. If it already has a condition, adds one with **and**. | Lambda |
| `And` | Both must hold | Lambda or specification |
| `Or` | Either may hold | Lambda or specification |
| `AndNot` | The new condition must not hold | Lambda or specification |
| `Xor` | Exactly one of the rule so far and the new condition holds | Lambda or specification |
| `Not` | Negates everything collected so far | Nothing |
| `Group` | Adds a group in parentheses with **and**. May also start the rule. | A nested builder |
| `OrGroup` | Adds a group in parentheses with **or** | A nested builder |
| `Build` | Returns the `ISpecification<T>` | Nothing |

The builder has no methods for `Implies`, `Iff`, `Nand` and `Nor`. Call those on the result of `Build()`.

## Order matters

The builder works from left to right. There is no operator precedence: each step applies to everything before it.

```csharp
ISpecification<User> mixed = Spec.For<User>()
    .Where(u => u.Age >= 18)
    .And(u => u.IsActive)
    .Or(u => u.Email.Contains("admin"))
    .AndNot(u => u.IsBanned)
    .Build();

Console.WriteLine(mixed.Describe());
```

```text
((Age >= 18 AND IsActive) OR Email.Contains("admin")) AND NOT IsBanned
```

If you want other parentheses, use a group.

## Groups

`Group` joins the conditions inside it first, then adds the result with and:

```csharp
ISpecification<User> grouped = Spec.For<User>()
    .Where(u => u.Age >= 18)
    .Group(g => g
        .Where(u => u.IsActive)
        .Or(u => u.Email.Contains("test")))
    .Build();

Console.WriteLine(grouped.Describe());
```

```text
Age >= 18 AND (IsActive OR Email.Contains("test"))
```

`OrGroup` adds the group with or:

```csharp
ISpecification<User> orGrouped = Spec.For<User>()
    .Where(u => u.Email.Contains("admin"))
    .OrGroup(g => g
        .Where(u => u.Age >= 18)
        .And(u => u.IsActive))
    .Build();

Console.WriteLine(orGrouped.Describe());
```

```text
Email.Contains("admin") OR (Age >= 18 AND IsActive)
```

Groups can contain other groups.

## Using existing specifications

`And`, `Or`, `AndNot` and `Xor` accept specifications as well as lambdas:

```csharp
ISpecification<User> adult = Spec.Where<User>(u => u.Age >= 18).Named("Adult");

ISpecification<User> activeAndAdult = Spec.For<User>()
    .Where(u => u.IsActive)
    .And(adult)
    .Build();

Console.WriteLine(activeAndAdult.Describe());   // "IsActive AND Adult"
```

`Where` takes a lambda. To start a rule from a specification, use `Group` or start with the specification itself: `adult.And(...)`.

## Adding conditions one at a time

Because the builder keeps its state, you can fill it step by step. An empty builder builds a specification that matches everything, which is what you want from a search form with no filters filled in.

```csharp
int? minimumAge = 21;
string? emailPart = null;
bool activeOnly = true;

SpecificationBuilder<User> builder = Spec.For<User>();

if (minimumAge is int age)
    builder.Where(u => u.Age >= age);

if (emailPart is not null)
    builder.Where(u => u.Email.Contains(emailPart));

if (activeOnly)
    builder.Where(u => u.IsActive);

ISpecification<User> search = builder.Build();

Console.WriteLine(search.Describe());   // "Age >= 21 AND IsActive"
```

Use `Where` for every step here. It works for the first condition and for the following ones, while `And` needs a rule that has already been started.

## Other entry points on Spec

| Method | Result |
|--------|--------|
| `Spec.Where<T>(lambda)` | A specification from one lambda |
| `Spec.Any<T>()`, `Spec.None<T>()` | Always and never satisfied. See [Defining specifications](defining-specifications.md). |
| `Spec.Parameterized<T, TParam>(lambda)` | A [template with one input](../conditions/parameterized.md) |
| `Spec.Parse<T>(text)`, `Spec.TryParse<T>(text, ...)` | A specification from a [text filter](../dynamic/text-filters.md) |
| `Spec.FromJson<T>(json)` | A specification from [JSON rules](../dynamic/json-rules.md) |
| `Spec.Query<T>()` | A [query specification](../querying/query-specifications.md) with ordering, paging and a projection |

## Edge cases and limits

- **Starting the rule.** `And`, `Or`, `AndNot`, `Xor`, `Not` and `OrGroup` on an empty builder throw `InvalidOperationException`: "Specification not started. Call Where() first."
- **Empty groups match everything.** `OrGroup(g => g)` adds "or true", so the whole rule is always satisfied. Check that a group built from input has at least one condition.
- **The builder is mutable, its results are not.** You can call `Build()`, add more conditions and call `Build()` again. The first specification does not change. Do not share one builder between threads.
- **Implicit conversion.** A builder converts to `Specification<T>` without `Build()`: `Specification<User> s = Spec.For<User>().Where(...)`. The conversion takes a copy of the expression, so names given with `Named` are lost and parts that change over time are frozen. Prefer `Build()`.
- **Null arguments.** A null lambda or specification throws `ArgumentNullException`. A null group delegate throws `NullReferenceException`.
- **Long chains.** The builder has no limit of its own on the number of conditions. See [Very long chains](combining.md#very-long-chains).

A built specification works in memory and translates to SQL like any other, as long as your lambdas do.

## See also

- [Combining](combining.md): the same operators as extension methods
- [Property conditions](../conditions/properties.md): ready-made comparisons for one property
- [Conditional rules](../conditions/conditional.md): `OnlyWhen`, `SkipWhen` and `AsOptional`
