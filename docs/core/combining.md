---
title: "Combining specifications"
description: "Join specifications with And, Or, Not, AndNot, Xor, Implies, Iff, Nand and Nor, or with the C# operators."
sidebar_label: "Combining"
---

Business rules are usually made of smaller rules. You can join any two specifications for the same type into a new one, and use the result like any other: check an object, send it to a query provider, or combine it again.

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

public class Customer
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public bool IsActive { get; set; }
    public bool IsPremium { get; set; }
    public bool IsVerified { get; set; }
}

ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18);
ISpecification<Customer> rich = Spec.Where<Customer>(c => c.Balance >= 10000);
ISpecification<Customer> active = Spec.Where<Customer>(c => c.IsActive);

ISpecification<Customer> target = adult.And(rich.Or(active));

Customer omar = new() { Name = "Omar", Age = 41, Balance = 2500, IsActive = true };
Console.WriteLine(target.IsSatisfiedBy(omar));   // True
Console.WriteLine(target.Describe());            // "Age >= 18 AND (Balance >= 10000 OR IsActive)"
```

The operands do not change. Every method returns a new specification, so you can reuse the parts freely.

## Combining classes

Specification classes combine in the same way, and they bring their names along:

```csharp
public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class RichCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= 10000;
}

public class ActiveCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsActive;
}
```

```csharp
Specification<Customer> sameTarget =
    new AdultCustomer() & (new RichCustomer() | new ActiveCustomer());

Console.WriteLine(sameTarget.IsSatisfiedBy(omar));   // True
Console.WriteLine(sameTarget.Describe());
// "AdultCustomer AND (RichCustomer OR ActiveCustomer)"
```

To reuse the combination, derive from the class of its operator. The table below lists one for each method:

```csharp
public class AdultRichCustomer() : AndSpecification<Customer>(
    new AdultCustomer(), new RichCustomer());
```

```csharp
Console.WriteLine(new AdultRichCustomer().IsSatisfiedBy(omar));   // False
```

You can mix the styles as well: `new AdultCustomer().And(rich)`.

## Methods

All of these are extension methods on `ISpecification<T>` and return `ISpecification<T>`.

| Method | Satisfied when | Class |
|--------|----------------|-------|
| `a.And(b)` | both are satisfied | `AndSpecification<T>` |
| `a.Or(b)` | at least one is satisfied | `OrSpecification<T>` |
| `a.Not()` | `a` is not satisfied | `NotSpecification<T>` |
| `a.AndNot(b)` | `a` is satisfied and `b` is not | `AndNotSpecification<T>` |
| `a.Xor(b)` | exactly one is satisfied | `XorSpecification<T>` |
| `a.Implies(b)` | `a` is not satisfied, or `b` is | `ImpliesSpecification<T>` |
| `a.Iff(b)` | both are satisfied or both are not | `IffSpecification<T>` |
| `a.Nand(b)` | not both are satisfied | `NandSpecification<T>` |
| `a.Nor(b)` | neither is satisfied | `NorSpecification<T>` |

The same in a truth table:

| `a` | `b` | And | Or | AndNot | Xor | Implies | Iff | Nand | Nor |
|-----|-----|-----|----|--------|-----|---------|-----|------|-----|
| true | true | true | true | false | false | true | true | false | false |
| true | false | false | true | true | true | false | false | true | false |
| false | true | false | true | false | true | true | false | true | false |
| false | false | false | false | false | false | true | true | true | true |

All of them work in memory and translate to SQL.

There is no operator precedence between methods. A chain is read from left to right, so `a.Or(b).And(c)` means `(a || b) && c`. Nest the calls to group differently: `a.Or(b.And(c))`.

### Implies: if this, then that

`Implies` is the natural way to write "premium customers must be verified". It says nothing about customers who are not premium, so they pass.

```csharp
ISpecification<Customer> premium = Spec.Where<Customer>(c => c.IsPremium);
ISpecification<Customer> verified = Spec.Where<Customer>(c => c.IsVerified);

ISpecification<Customer> premiumMustBeVerified = premium.Implies(verified);

bool regular = premiumMustBeVerified.IsSatisfiedBy(new() { IsPremium = false });                        // true
bool unverified = premiumMustBeVerified.IsSatisfiedBy(new() { IsPremium = true });                      // false
bool complete = premiumMustBeVerified.IsSatisfiedBy(new() { IsPremium = true, IsVerified = true });     // true
```

### Iff: both or neither

```csharp
// A customer is active if and only if they are verified
ISpecification<Customer> consistent = active.Iff(verified);

bool mismatch = consistent.IsSatisfiedBy(new() { IsActive = true, IsVerified = false });   // false
```

### Xor, Nand and Nor

```csharp
ISpecification<Customer> oneOfThem = adult.Xor(rich);    // adult or rich, but not both
ISpecification<Customer> notBoth = adult.Nand(rich);     // anything except adult and rich together
ISpecification<Customer> neither = adult.Nor(rich);      // not adult and not rich
```

For more than two specifications ("exactly two of these", "none of these"), see [Counting](counting.md). `a.Xor(b).Xor(c)` does **not** mean "exactly one of three". It is satisfied when an odd number of them is.

## C# operators

The four basic operations also exist as operators:

| Operator | Same as |
|----------|---------|
| `a & b` | `a.And(b)` |
| `a \| b` | `a.Or(b)` |
| `a ^ b` | `a.Xor(b)` |
| `!a` | `a.Not()` |

```csharp
ISpecification<Customer> eligible = (adult | rich) & !premium;

bool isEligible = eligible.IsSatisfiedBy(omar);   // true
```

The normal C# precedence applies: `!` binds tightest, then `&`, then `^`, then `|`. Use `&` and `|`, not `&&` and `||`, which do not compile for specifications. The combined rule still short-circuits when it is evaluated.

Which operands you can use depends on your compiler:

| Operands | Needs | Result type |
|----------|-------|-------------|
| At least one is a `Specification<T>` (your own class, for example). For `!`, the operand itself. | Any C# version | `Specification<T>` |
| All are typed as `ISpecification<T>` | C# 14 or later in your project | `ISpecification<T>` |

With an older compiler, convert one operand with `AsSpecification()`:

```csharp
Specification<Customer> older = adult.AsSpecification() & !premium.AsSpecification();
```

`AsSpecification()` is also handy when you need a `Specification<T>` for the [implicit conversion to an expression](evaluating.md#implicit-conversion-to-an-expression).

## What query providers see

A combined specification is one lambda with a shared parameter. No sub-expression is invoked, so Entity Framework Core translates it like a condition written by hand:

```csharp
// db.Customers is a DbSet<Customer> from your application
IQueryable<string> names = db.Customers
    .Where(adult.AndNot(premium))
    .Select(c => c.Name);
```

```sql
SELECT [c].[Name]
FROM [Customers] AS [c]
WHERE [c].[Age] >= 18 AND [c].[IsPremium] = CAST(0 AS bit)
```

## Combining plain expressions

The library also has `And` and `Or` extension methods for `Expression<Func<T, bool>>`. They are useful when you have lambdas and not specifications. Both merge the two lambdas into one with a shared parameter, so the result stays translatable:

```csharp
Expression<Func<Customer, bool>> isAdult = c => c.Age >= 18;
Expression<Func<Customer, bool>> hasMoney = x => x.Balance >= 10000;

Expression<Func<Customer, bool>> both = isAdult.And(hasMoney);
Expression<Func<Customer, bool>> either = isAdult.Or(hasMoney);

Console.WriteLine(both);
```

```text
c => ((c.Age >= 18) AndAlso (c.Balance >= 10000))
```

## Edge cases and limits

### Null operands

Every method and operator throws `ArgumentNullException` when an operand is null. To treat a missing filter as "matches everything", use [`AsOptional()`](../conditions/conditional.md).

### Large Xor and Iff operands

`Xor` and `Iff` need each operand twice when they are written with and, or and not. The library chooses the form by size:

| Operands | Expression of `a.Xor(b)` | Expression of `a.Iff(b)` |
|----------|--------------------------|--------------------------|
| Both have at most 256 expression nodes | `(a && !b) \|\| (!a && b)` | `(a && b) \|\| (!a && !b)` |
| Either is larger | `(a ? 1 : 0) != (b ? 1 : 0)` | `(a ? 1 : 0) == (b ? 1 : 0)` |

Ordinary rules always get the first form. The second holds each operand once, so a long chain such as `a.Xor(b).Xor(c)...` grows linearly and stays fast to build, evaluate and translate. Its result is the same, also for rows where a column is null: a row whose condition is unknown in SQL is not selected, as in memory.

Two things differ with the second form: the display features show it as a `!=` or `==` comparison, and `ToFilterString()` and `ToJson()` throw `NotSupportedException`, because filter rules only express and, or and not.

### Very long chains

Chains of thousands of operands are supported. You only need this section if you generate rules by the thousand.

- **Any operator, any direction.** A chain built with the methods, the C# operators or the [builder](builder.md) builds its expression in a loop, in linear time. This holds for `a.And(b).And(c)`, for `a.And(b.And(c))`, for mixed operators, for chains that pass through `Not()` or `Named()` on each step, and for your own subclasses of the operator classes.
- **Grouping.** A run of up to 1,000 consecutive `And` (or `Or`) operands is nested to the left, as written: `((a && b) && c) && d`. A longer run is split in halves until each part has at most 1,000 operands. The order of evaluation and the short-circuiting stay the same. Only the parentheses in the SQL and in the text of `Explain()` change. `Describe()` and `ToString()` do not.
- **Chains that cannot be regrouped**, such as alternating `And` and `Or` or a long `Xor`, stay as deep as they are long. They still compile and evaluate in memory (tested with 100,000 operands).
- **Nesting to the right uses stack.** A chain built one operand at a time (nested to the left) uses almost no stack when it is evaluated. One nested to the right, such as `a.Xor(b.Xor(c.Xor(...)))`, uses about 12 to 17 bytes of the calling thread's stack per operand. About 60,000 to 85,000 operands fit on a 1 MB thread.
- **Parameter name.** When the operands of a chain nested to the right use different lambda parameter names, the combined lambda takes its name from the larger side.

How such expressions are compiled is described in [Performance](performance.md).

### The parameter of the combined lambda

The combined lambda has a parameter with the same type and name as one of the operands, but it is not always the same `ParameterExpression` object. Do not compare it by reference in your own expression code.

A new parameter is created when the second operand hands a lambda or a query to a method as a value, for example `c.Children.AsQueryable().Any(other.ToExpression())` or a query held in a variable, field, property or array element. It keeps the two lambdas apart when the provider inlines them.

The practical results:

- You can keep a merged specification in a property or through `Cached()`, use its lambda inside a later operand, and Entity Framework Core still translates the result.
- A query filtered by one operand can be combined in either order, whether it is declared as `IQueryable<T>`, `IEnumerable<T>` or another sequence interface.
- Captured lists, as in `ids.Contains(c.Id)`, are recognised as not being queries, also through a cast or an array element. Folding thousands of such operands takes linear time.
- A value read through a property or a method call always gets a new parameter, because the library never runs your property getters while it combines.
- Recursive predicates (lambdas that refer to themselves through a captured variable) can be combined in either position.

## See also

- [Counting](counting.md): all, any, exactly, at least and at most
- [Fluent builder](builder.md): the same operators in one chain
- [Conditional rules](../conditions/conditional.md): apply a rule only in some situations
- [Logic analysis](../explaining/logic-analysis.md): truth tables, equivalence and contradictions
