---
title: "Logic analysis"
description: "Find rules that can never match, always match or contain redundant conditions, and compare two rules by their logic."
---

Rules grow over time, and some end up contradicting themselves or repeating a condition. `Analyze` treats a specification as a boolean formula over its conditions and tells you what follows from its structure. It needs no test data.

```csharp
using Masterly.Specification;

ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18);
ISpecification<Customer> minor = Spec.Where<Customer>(c => c.Age < 18);
ISpecification<Customer> premium = Spec.Where<Customer>(c => c.Balance >= 100000);

Console.WriteLine(adult.And(minor).Analyze().IsContradiction); // true
Console.WriteLine(adult.Or(minor).Analyze().IsTautology); // true

// Adult OR (Adult AND Premium) is just Adult
SpecificationAnalysis analysis = adult.Or(adult.And(premium)).Analyze();
Console.WriteLine(string.Join(", ", analysis.RedundantConditions)); // Balance >= 100000

public class Customer
{
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public decimal? Discount { get; set; }
    public DateTime CreatedAt { get; set; }
}
```

### The same rules as classes

`Analyze` works the same way on specifications that derive from `Specification<T>`:

```csharp
using System.Linq.Expressions;

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class MinorCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age < 18;
}

public class CustomerWithBalance(decimal minimum) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= minimum;
}
```

```csharp
Console.WriteLine(new AdultCustomer().And(new MinorCustomer()).Analyze().IsContradiction); // true

SpecificationAnalysis classAnalysis = new AdultCustomer()
    .Or(new AdultCustomer().And(new CustomerWithBalance(100000)))
    .Analyze();

Console.WriteLine(string.Join(", ", classAnalysis.Conditions)); // Age >= 18, Balance >= 100000
Console.WriteLine(string.Join(", ", classAnalysis.RedundantConditions)); // Balance >= 100000
```

The analysis reads the condition inside each class, so the two `AdultCustomer` objects count as one condition. The report shows the conditions, not the class names.

## What the analysis reports

`Analyze()` returns a `SpecificationAnalysis`:

| Member | Meaning |
|---|---|
| `IsContradiction` | Nothing can ever satisfy the specification |
| `IsTautology` | Everything satisfies it |
| `IsContingent` | Neither of the two, so the outcome depends on the object |
| `Conditions` | The distinct conditions, as text |
| `RedundantConditions` | Conditions that never change the outcome, whatever the others are |
| `SatisfyingAssignments` | The number of truth table rows in which it is satisfied |
| `TruthTable` | One `TruthTableRow` per combination: `Values`, in the order of `Conditions`, and `Result` |
| `ToTruthTableString()` | The table as text |

Redundant conditions can be removed without changing what the specification matches. [`Simplify`](simplifying-and-comparing.md) removes the common cases for you.

## How conditions are counted

- The same condition written in two places counts once. Captured variables are compared by value.
- A comparison and its opposite count as one condition and its negation. That is why `Age >= 18` and `Age < 18` contradict each other above.
- `18 <= c.Age` is the same condition as `c.Age >= 18`.
- Constants `true` and `false` are not conditions. They are folded in.

## Truth tables

```csharp
Console.WriteLine(adult.Implies(premium).Analyze().ToTruthTableString());
```

```text
C1 = Age >= 18
C2 = Balance >= 100000

C1    | C2    | Result
true  | true  | true
true  | false | false
false | true  | true
false | false | true
```

The same table as objects:

```csharp
SpecificationAnalysis implication = adult.Implies(premium).Analyze();

foreach (TruthTableRow row in implication.TruthTable.Where(r => !r.Result))
    Console.WriteLine(string.Join(", ", row.Values));

Console.WriteLine($"{implication.SatisfyingAssignments} of {implication.TruthTable.Count}");
```

```text
True, False
3 of 4
```

## Compare two specifications

| Method | `true` proves that |
|---|---|
| `a.IsEquivalentTo(b)` | Both match exactly the same objects |
| `a.Entails(b)` | Everything that satisfies `a` also satisfies `b` |
| `a.IsMutuallyExclusiveWith(b)` | Nothing satisfies both |

```csharp
// De Morgan: NOT (a AND b) is the same as (NOT a) OR (NOT b)
Console.WriteLine(adult.And(premium).Not().IsEquivalentTo(adult.Not().Or(premium.Not()))); // true
Console.WriteLine(adult.And(premium).Entails(adult)); // true
Console.WriteLine(adult.Entails(adult.And(premium))); // false
Console.WriteLine(adult.IsMutuallyExclusiveWith(minor)); // true
```

You can compare a class with another class, or with an inline specification. Constructor arguments are compared by value:

```csharp
Console.WriteLine(new AdultCustomer().IsEquivalentTo(adult)); // true
Console.WriteLine(new AdultCustomer().IsMutuallyExclusiveWith(new MinorCustomer())); // true
Console.WriteLine(new CustomerWithBalance(500).IsEquivalentTo(new CustomerWithBalance(500))); // true
Console.WriteLine(new CustomerWithBalance(500).IsEquivalentTo(new CustomerWithBalance(900))); // false
```

### Check a refactored class

`IsEquivalentTo` is a good check after refactoring a rule. Keep the old version in a test and compare:

```csharp
public class OldDiscountRule : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() =>
        c => !(c.Age < 18 || c.Balance < 1000);
}

public class DiscountRule : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() =>
        c => c.Age >= 18 && c.Balance >= 1000;
}
```

```csharp
Console.WriteLine(new DiscountRule().IsEquivalentTo(new OldDiscountRule())); // true
```

See [Testing](../guides/testing.md) for more checks of this kind.

## True is a proof, false is not

The analysis does not know what the conditions mean. It treats each one as an independent switch. So `true` is certain, but `false` only means that the property does not follow from the structure:

```csharp
ISpecification<Customer> impossible = Spec.Where<Customer>(c => c.Age > 20 && c.Age < 10);

Console.WriteLine(impossible.Analyze().IsContradiction); // false
Console.WriteLine(Spec.Where<Customer>(c => c.Age >= 21).Entails(adult)); // false
```

No customer is older than 20 and younger than 10, and everyone who is 21 is also 18. Both facts come from arithmetic on `Age`, which this analysis does not do.

## Edge cases and limits

- At most 16 distinct conditions are supported, counted over both specifications when you compare two. More throw `NotSupportedException`.
- A comparison and its opposite are kept as two conditions when the member is nullable, `float`, `double` or `Half`. There `!(x < 5)` and `x >= 5` differ for `null` and `NaN`.
- Values must match exactly to count as the same: `1.0m` and `1.00m` are different conditions, as are the same instant at two offsets. The rules are the same as for [structural equality](simplifying-and-comparing.md).
- The analysis runs in memory and never runs a query.

### Conditions that read the clock

A relative condition from [`Temporal<T>`](../conditions/dates-and-times.md) is read as a fixed time each time it is looked at. On the system clock, two reads give two different times, so even the same specification is not recognised as itself:

```csharp
ISpecification<Customer> recent = Temporal<Customer>.For(c => c.CreatedAt).WithinLastDays(30);

Console.WriteLine(recent.IsEquivalentTo(recent)); // false

DateTimeOffset instant = new(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);
Console.WriteLine(recent.AsOf(instant).IsEquivalentTo(recent.AsOf(instant))); // true
```

Fix the moment with [`AsOf`](time-travel.md) first, as in the last line. `DateTime.UtcNow` written in a lambda does not have this problem, because it is kept as it is.

## See also

- [Simplifying and comparing](simplifying-and-comparing.md)
- [Combining](../core/combining.md): all the logical operators.
- [Testing](../guides/testing.md)
