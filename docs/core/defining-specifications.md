---
title: "Defining specifications"
description: "Write a specification as a class, as an inline lambda, with constructor parameters, or by implementing the interface yourself."
---

A specification gives a condition a name and a single home. Instead of repeating `c.Age >= 18 && c.IsActive` in services, queries and validators, you write it once and use the same object everywhere.

## A specification class

Derive from `Specification<T>` and override `ToExpression()`:

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

public class Customer
{
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public bool IsActive { get; set; }
}

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}
```

```csharp
Customer omar = new() { Name = "Omar", Age = 41, Balance = 18000, IsActive = true };

Console.WriteLine(new AdultCustomer().IsSatisfiedBy(omar));   // True
```

You return a lambda [expression](https://learn.microsoft.com/dotnet/csharp/advanced-topics/expression-trees/), not a method body. That is what lets the same rule run in memory, translate to SQL and be explained condition by condition.

A class is a good choice when the rule has a business name or is used in more than one place. The class name also appears in [traces and descriptions](../explaining/named.md).

> **Note:** A `Specification<T>` holds a condition only, so it has no `Include`, `OrderBy` or `Take`. For a class that describes a whole query, derive from [`QuerySpecification<T>`](../querying/query-specifications.md#two-ways-to-write-one). In Ardalis.Specification, `Specification<T>` is the whole query; [Coming from Ardalis.Specification](../querying/from-ardalis.md) maps one library to the other.

## An inline specification

When a rule does not need a class, create it from a lambda:

```csharp
ISpecification<Customer> premium = Spec.Where<Customer>(c => c.Balance >= 10000);
```

`Spec.Where` returns an `ExpressionSpecification<T>`. You can also create one directly, which gives you a variable typed as a class:

```csharp
ExpressionSpecification<Customer> active = new(c => c.IsActive);
```

The type of the variable matters in a few places, because the implicit conversion to an expression belongs to `Specification<T>` and not to the interface. See [Implicit conversion](evaluating.md#implicit-conversion-to-an-expression).

### Other ways to create one

| To build a rule from | Use |
|----------------------|-----|
| several conditions, step by step | [`Spec.For<T>()`](builder.md) |
| one property and a comparison | [`Property<T>.For(...)`](../conditions/properties.md) |
| a date or time property | [`Temporal<T>.For(...)`](../conditions/dates-and-times.md) |
| a lambda with one input supplied later | [`Spec.Parameterized(...)`](../conditions/parameterized.md) |
| a filter written as text | [`Spec.Parse` and `Spec.TryParse`](../dynamic/text-filters.md) |
| a filter stored as JSON | [`Spec.FromJson`](../dynamic/json-rules.md) |
| a whole query with ordering and paging | [`Spec.Query<T>()`, or a class that derives from `QuerySpecification<T>`](../querying/query-specifications.md#two-ways-to-write-one) |

## Class or fluent?

Every condition can be written in either style. These pairs mean the same:

| | Fluent or inline | Class |
|---|---|---|
| Define | `Spec.Where<Customer>(c => c.Age >= 18)` | `class AdultCustomer : Specification<Customer>` |
| Name | `.Named("Adult")` | The type name |
| Use | `adult.IsSatisfiedBy(omar)` | `new AdultCustomer().IsSatisfiedBy(omar)` |
| Combine | `adult.And(premium)` | `new AdultCustomer().And(new PremiumCustomer())` |
| Input | A captured variable, or [`Spec.Parameterized`](../conditions/parameterized.md) | A constructor parameter |

| Prefer a class when | Prefer the fluent style when |
|---|---|
| the rule has a name in your business | the rule is used in one place |
| several services or queries share it | you assemble conditions from user input |
| it deserves its own tests and its own file | a ready-made condition, such as `WithinLastDays(30)`, says it best |

### A class around a fluent condition

You can have both: let the [builder](builder.md), [`Property<T>`](../conditions/properties.md) or [`Temporal<T>`](../conditions/dates-and-times.md) write the condition, and give it a class. Create the condition once, in a field, and return its expression:

```csharp
public class WorkingAgeCustomer : Specification<Customer>
{
    private readonly ISpecification<Customer> _rule =
        Property<Customer>.For(c => c.Age).InRange(18, 65);

    public override Expression<Func<Customer, bool>> ToExpression() => _rule.ToExpression();
}
```

```csharp
Console.WriteLine(new WorkingAgeCustomer().IsSatisfiedBy(omar));   // True
```

> **Note:** Keep the field. `IsSatisfiedBy` calls `ToExpression()` every time and reuses the compiled delegate only while the expression stays the same. A condition that is created again inside `ToExpression()` can hold new objects on each call, and is then compiled again on each call.

## A specification with parameters

Take the values in the constructor and use them in the lambda:

```csharp
public class MinimumBalance(decimal minimum) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= minimum;
}
```

```csharp
Console.WriteLine(new MinimumBalance(15000).IsSatisfiedBy(omar));   // True
Console.WriteLine(new MinimumBalance(20000).IsSatisfiedBy(omar));   // False
```

The lambda reads the field, so Entity Framework Core sends the value as a query parameter instead of writing it into the SQL text.

## A reusable combination

Every operator is a public class with a constructor. Derive from one to give a combination its own name:

```csharp
public class AdultPremiumCustomer : AndSpecification<Customer>
{
    public AdultPremiumCustomer()
        : base(new AdultCustomer(), new MinimumBalance(10000))
    {
    }
}
```

```csharp
Console.WriteLine(new AdultPremiumCustomer().IsSatisfiedBy(omar));   // True
```

When the meaning of "premium" changes, you change `MinimumBalance(10000)` once and every query and combination follows.

You can write the same thing by keeping the combination in a field and returning its expression:

```csharp
public class TrustedCustomer : Specification<Customer>
{
    private readonly ISpecification<Customer> _rule = new AdultCustomer().And(new MinimumBalance(5000));

    public override Expression<Func<Customer, bool>> ToExpression() => _rule.ToExpression();
}
```

Both work the same way in queries. The operator subclass also keeps its parts visible: explanations can name `AdultCustomer` and `MinimumBalance`, because they read `Left` and `Right`. The second form only exposes the combined lambda.

If an operator subclass also overrides `ToExpression()`, that expression is what it means everywhere: in `IsSatisfiedBy`, in queries and in explanations. `Left` and `Right` are then no longer used. A class that writes `IsSatisfiedBy` as well decides its in-memory form itself, and `base.IsSatisfiedBy` still evaluates the parts.

## Specifications that always or never match

| Create with | Type | `IsSatisfiedBy` |
|-------------|------|-----------------|
| `Spec.Any<T>()` | `AnySpecification<T>` | always `true` |
| `Spec.None<T>()` | `NoneSpecification<T>` | always `false` |

They are useful as a neutral starting value or a default:

```csharp
ISpecification<Customer> filter = Spec.Any<Customer>();

bool onlyActive = true;
if (onlyActive)
{
    filter = filter.And(active);
}

Console.WriteLine(filter.IsSatisfiedBy(omar));   // True
```

## The types behind it

| Type | Purpose |
|------|---------|
| `ISpecification<T>` | The contract: `bool IsSatisfiedBy(T obj)` and `Expression<Func<T, bool>> ToExpression()`. |
| `Specification<T>` | Abstract base class. Implements `IsSatisfiedBy` from your expression, and adds the operators and the implicit conversion. |
| `ExpressionSpecification<T>` | A specification made from a lambda. |
| `ICompositeSpecification<T>` | A specification with a `Left` and a `Right` operand. |
| `CompositeSpecification<T>` | Abstract base class for two-operand specifications. Its protected constructor takes `left` and `right`. |
| `AndSpecification<T>`, `OrSpecification<T>`, `AndNotSpecification<T>`, `XorSpecification<T>`, `ImpliesSpecification<T>`, `IffSpecification<T>`, `NandSpecification<T>`, `NorSpecification<T>` | One class per [operator](combining.md), each with a `(left, right)` constructor. |
| `NotSpecification<T>` | Negation. `Inner` is the specification it negates. |
| `AnySpecification<T>`, `NoneSpecification<T>` | Always and never satisfied. Both are sealed. |
| `ISpecificationParser<TCriteria>` | A contract for turning a specification into another criteria object, such as NHibernate's `ICriteria`, through `TCriteria Parse<T>(ISpecification<T>)`. The library defines it for your adapters and has no implementation of its own. |

### Writing your own operator

Derive from `CompositeSpecification<T>` when you need a two-operand rule the library does not have:

```csharp
public class FirstUnlessSecond<T>(ISpecification<T> left, ISpecification<T> right)
    : CompositeSpecification<T>(left, right)
{
    public override Expression<Func<T, bool>> ToExpression() =>
        Left.And(Right.Not()).ToExpression();
}
```

```csharp
ISpecification<Customer> adultNotPremium = new FirstUnlessSecond<Customer>(new AdultCustomer(), premium);

Console.WriteLine(adultNotPremium.IsSatisfiedBy(omar));   // False
```

Build on `And`, `Or` and `Not`. They merge the two lambdas into one with a shared parameter, which is what keeps the result translatable.

### Implementing the interface directly

You can implement `ISpecification<T>` yourself, but `Specification<T>` does more for you: it compiles the expression once, and it gives you the operators and the implicit conversion. If you already have an object that only implements the interface, `AsSpecification()` turns it into a `Specification<T>`.

## Edge cases and limits

- **A lambda for an expression tree uses older C# syntax.** The compiler rejects pattern matching (`is >= 18`), `?.`, switch expressions and collection expressions inside it. Write `c.Email != null && c.Email.Contains("@")`.
- **Methods you call in the lambda run in memory.** A call to your own method works with `IsSatisfiedBy`, but a query provider cannot translate it.
- **Overriding `IsSatisfiedBy`** is possible, because it is virtual. Keep it equivalent to `ToExpression()`: in-memory checks use the first, while queries and the explaining features use the second.
- **Null arguments.** `new ExpressionSpecification<T>(null)` and every operator constructor with a null operand throw `ArgumentNullException`.
- **`array.Contains(x)` is rewritten.** From C# 14 the compiler turns it into a span call. `ExpressionSpecification<T>` changes it back to `Enumerable.Contains`, so query providers can translate it.

## See also

- [Evaluating](evaluating.md): checking objects and using the expression
- [Combining](combining.md): operators and methods that join specifications
- [Parameterized specifications](../conditions/parameterized.md)
- [Query specifications](../querying/query-specifications.md): a filter with its ordering, paging and includes
