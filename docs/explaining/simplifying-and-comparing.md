---
title: "Simplifying and comparing"
description: "Reduce a specification to its smallest form, and compare specifications by what they express instead of by reference."
---

Specifications built step by step, or from user input, often carry leftovers: conditions that are always true, duplicates, double negations. `Simplify` removes them. `IsStructurallyEqualTo` and `SpecificationEqualityComparer<T>` tell you whether two specifications express the same condition.

## Simplify

```csharp
using Masterly.Specification;

int minAge = 18;

ISpecification<Customer> messy = Spec.Any<Customer>()
    .And(Spec.Where<Customer>(c => c.Age >= minAge))
    .And(Spec.Where<Customer>(c => c.Age < 65).Not().Not())
    .And(Spec.Where<Customer>(c => c.Age >= 18));

ISpecification<Customer> clean = messy.Simplify();

Console.WriteLine(clean.ToExpression().Body); // ((o.Age >= 18) AndAlso (o.Age < 65))
Console.WriteLine(clean.Describe()); // Age >= 18 AND Age < 65
Console.WriteLine(Spec.Where<Customer>(c => c.Age < 18).Not().Simplify().Describe()); // Age >= 18

public class Customer
{
    public string? Name { get; set; }
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public bool IsActive { get; set; }
    public double Rating { get; set; }
    public DateTime CreatedAt { get; set; }
}
```

The result is a new specification that matches the same objects. The original is not changed. It still translates to SQL, and the SQL is shorter too.

| Rule | Before | After |
|---|---|---|
| Captured variables become constants | `Age >= minAge` | `Age >= 18` |
| Constants are folded | `x && true`, `x \|\| true` | `x`, `true` |
| Duplicates are removed | `x && x` | `x` |
| Opposites cancel | `x && !x`, `x \|\| !x` | `false`, `true` |
| Double negations cancel | `!!x` | `x` |
| Negated comparisons are rewritten | `!(Age < 18)` | `Age >= 18` |
| Comparisons with `true` or `false` are unwrapped | `IsActive == false` | `!IsActive` |
| Absorbed conditions are removed | `x && (x \|\| y)`, `x \|\| (x && y)` | `x` |
| Conditionals with a constant or equal branches are reduced | `x ? y : false` | `x && y` |

### Simplify a class

A class can be simplified too, alone or as part of a combination:

```csharp
using System.Linq.Expressions;

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class CustomerOlderThan(int age) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age > age;
}

public class ContactableCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() =>
        c => c.IsActive == true && !(c.Age < 18);
}
```

```csharp
ISpecification<Customer> contactable = new ContactableCustomer().Simplify();
Console.WriteLine(contactable.Describe()); // IsActive AND Age >= 18

// Both classes check the age, so one check is enough
ISpecification<Customer> combined = new AdultCustomer().And(new ContactableCustomer()).Simplify();
Console.WriteLine(combined.Describe()); // Age >= 18 AND IsActive

// The constructor argument becomes a constant
Console.WriteLine(new CustomerOlderThan(65).Not().Simplify().Describe()); // Age <= 65
```

The class itself does not change. The result is an `ExpressionSpecification<T>`, not a `ContactableCustomer`, so name it if you want to see the name later:

```csharp
ISpecification<Customer> named = new ContactableCustomer().Simplify().Named("Contactable customer");
Console.WriteLine(named.ToTreeString());
```

```text
Contactable customer (AND)
|-- IsActive
`-- Age >= 18
```

### When to use it

- Before showing or storing a rule that was assembled in code.
- Before sending a large generated filter to a database.

`Simplify` works on one expression, so names and messages inside the specification are lost. Keep the original for [tracing](tracing.md), or name the result.

### What it leaves alone

- **Evaluation order.** A condition is absorbed only by an equal one that comes *before* it. A null check that protects a later condition is never removed.
- **Nullable and floating-point members.** `!(Rating < 5)` stays as it is, because it differs from `Rating >= 5` for `null` and `NaN`.
- **Arithmetic on values.** `Age > 20 && Age > 10` keeps both conditions.

```csharp
Console.WriteLine(Spec.Where<Customer>(c => !(c.Rating < 5)).Simplify().Describe()); // NOT Rating < 5
Console.WriteLine(Spec.Where<Customer>(c => c.Age > 20 && c.Age > 10).Simplify().Describe()); // Age > 20 AND Age > 10
```

Captured values, and the clock of relative date conditions, are read once, when you call `Simplify`. The result no longer follows them. Simplify again when they change.

## Compare by structure

Two specifications that you create separately are different objects, even when they contain the same condition. `IsStructurallyEqualTo` compares their expressions instead. Parameter names are ignored, and captured variables are compared by value:

```csharp
int a = 18, b = 18;

ISpecification<Customer> first = Spec.Where<Customer>(c => c.Age >= a);
ISpecification<Customer> second = Spec.Where<Customer>(x => x.Age >= b);

Console.WriteLine(first.Equals(second)); // false
Console.WriteLine(first.IsStructurallyEqualTo(second)); // true
```

Classes follow the same rules. The type does not matter, only the condition and the values passed to the constructor:

```csharp
Console.WriteLine(new CustomerOlderThan(65).Equals(new CustomerOlderThan(65))); // false
Console.WriteLine(new CustomerOlderThan(65).IsStructurallyEqualTo(new CustomerOlderThan(65))); // true
Console.WriteLine(new CustomerOlderThan(65).IsStructurallyEqualTo(new CustomerOlderThan(70))); // false
Console.WriteLine(new AdultCustomer().IsStructurallyEqualTo(first)); // true
```

Comparing with `null` gives `false`.

### Use specifications as keys

`SpecificationEqualityComparer<T>.Instance` is an `IEqualityComparer<ISpecification<T>>` with the same rules. Use it to remove duplicates, or to key a cache by filter:

```csharp
HashSet<ISpecification<Customer>> unique = new(SpecificationEqualityComparer<Customer>.Instance);

Console.WriteLine(unique.Add(first)); // true
Console.WriteLine(unique.Add(second)); // false
```

With classes, the comparer lets you look up a result by a new object with the same values:

```csharp
Dictionary<ISpecification<Customer>, int> counts = new(SpecificationEqualityComparer<Customer>.Instance)
{
    [new CustomerOlderThan(65)] = 12
};

Console.WriteLine(counts[new CustomerOlderThan(65)]); // 12
Console.WriteLine(counts.ContainsKey(new CustomerOlderThan(70))); // false
```

A key must not change while it is in the collection. Specifications that read changing variables or the clock are not safe keys. Use `Simplify()` or [`AsOf`](time-travel.md) to fix their values first.

### Structure or logic

| Method | Compares | `a && b` and `b && a` |
|---|---|---|
| `IsStructurallyEqualTo` | The shape of the expression | different |
| `IsEquivalentTo` | The logic, with up to 16 conditions | equivalent |

```csharp
ISpecification<Customer> active = Spec.Where<Customer>(c => c.IsActive);

Console.WriteLine(first.And(active).IsStructurallyEqualTo(active.And(first))); // false
Console.WriteLine(first.And(active).IsEquivalentTo(active.And(first))); // true
```

See [Logic analysis](logic-analysis.md) for `IsEquivalentTo` and `Entails`.

## How captured values are compared

These rules hold for `IsStructurallyEqualTo`, the comparer, `IsEquivalentTo`, `Entails` and `Simplify`. Values are equal only when they behave the same.

| Captured value | Equal when |
|---|---|
| String, array, `List<T>` or `ImmutableArray<T>` of values or strings | The contents are equal, in order |
| Any other collection, such as `HashSet<T>` or a dictionary | It is the same instance, because it may carry its own comparer |
| `IQueryable` | It is the same instance. It is never enumerated |
| `DateTimeOffset` | The instant and the offset are equal |
| `DateTime` | The value and the `Kind` are equal |
| `double`, `float` | The bits are equal, so `0.0` and `-0.0` differ |
| `decimal` | The value and the scale are equal, so `1.0m` and `1.00m` differ |

```csharp
List<int> ages = [20, 30], sameAges = [20, 30];
HashSet<int> set = [20, 30], sameSet = [20, 30];

Console.WriteLine(Spec.Where<Customer>(c => ages.Contains(c.Age))
    .IsStructurallyEqualTo(Spec.Where<Customer>(c => sameAges.Contains(c.Age))));
Console.WriteLine(Spec.Where<Customer>(c => set.Contains(c.Age))
    .IsStructurallyEqualTo(Spec.Where<Customer>(c => sameSet.Contains(c.Age))));
```

```text
True
False
```

## Edge cases and limits

- `Simplify` assumes that conditions have no side effects.
- `Simplify` handles specifications of any depth, including chains that alternate `And` and `Or`, and flat chains of many thousands of conditions. Time and memory grow roughly in proportion to the number of conditions.
- Conditions joined with the non-short-circuit `&` and `|` are treated as one condition and not simplified inside.
- A relative condition from `Temporal<T>` on the system clock is not structurally equal to another one built the same way, because the clock moves between the two reads. `AsOf` fixes the moment.
- A null specification throws `ArgumentNullException`. The comparer accepts `null` and treats two nulls as equal.

## See also

- [Logic analysis](logic-analysis.md)
- [Performance](../core/performance.md)
- [Describing and visualizing](describing.md)
