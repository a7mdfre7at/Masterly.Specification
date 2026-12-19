---
title: "Evaluating"
description: "Check an object with IsSatisfiedBy, get the LINQ expression with ToExpression, and know what happens with nulls and across threads."
---

A specification answers two kinds of question. "Does this object satisfy the rule?" is answered in memory by `IsSatisfiedBy`. "Give me all rows that satisfy the rule" is answered by a query provider that receives `ToExpression()`.

## Checking one object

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
    public string[]? Tags { get; set; }
}

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class LicenseService
{
    private static readonly AdultCustomer Adult = new();

    public void IssueDrivingLicense(Customer customer)
    {
        if (!Adult.IsSatisfiedBy(customer))
            throw new InvalidOperationException($"{customer.Name} is not old enough.");

        // ...
    }
}
```

To throw with the reason included, use `EnsureSatisfiedBy`, described in [Tracing](../explaining/tracing.md).

## Getting the expression

`ToExpression()` returns the condition as an `Expression<Func<T, bool>>`. Any LINQ provider can use it:

```csharp
Customer sara = new() { Name = "Sara", Age = 16, Balance = 2500, IsActive = true };
Customer omar = new() { Name = "Omar", Age = 41, Balance = 18000, IsActive = true };

// In your application this is a DbSet or another query source
IQueryable<Customer> customers = new List<Customer> { sara, omar }.AsQueryable();

AdultCustomer adult = new();

List<Customer> adults = customers.Where(adult.ToExpression()).ToList();

Console.WriteLine(adults.Count);   // 1
```

A composed specification returns one lambda with one shared parameter and no nested invocations, so it translates to SQL like a lambda you wrote by hand:

```csharp
ISpecification<Customer> adultWithMoney = adult.And(Spec.Where<Customer>(x => x.Balance >= 10000));

Console.WriteLine(adultWithMoney.ToExpression());
```

```text
c => ((c.Age >= 18) AndAlso (c.Balance >= 10000))
```

## Implicit conversion to an expression

`Specification<T>` converts to `Expression<Func<T, bool>>` on its own, so you can pass a specification where an expression is expected. That covers every LINQ method on a query, and methods of other libraries:

```csharp
Expression<Func<Customer, bool>> expression = adult;

int count = customers.Count(adult);             // 1
bool any = customers.Any(adult);                // true
Customer first = customers.First(adult);
Customer? single = customers.SingleOrDefault(adult);

Console.WriteLine(first.Name);                  // "Omar"
```

The conversion depends on the type of the variable:

| Variable type | In an `IQueryable<T>` method | In an `IEnumerable<T>` method |
|---------------|------------------------------|-------------------------------|
| `Specification<T>` or your own class | Converts by itself | `Where`, `WhereNot`, `Any`, `All`, `Count` and `Partition` accept it |
| `ISpecification<T>` | `Where`, `WhereNot`, `Any`, `All` and `Count` accept it; for other methods call `ToExpression()` | Same methods as above |

Combinators such as `And`, and factories such as `Spec.Where`, return `ISpecification<T>`:

```csharp
List<Customer> matches = customers.Where(adultWithMoney).ToList();              // accepted directly
Customer richest = customers.First(adultWithMoney.ToExpression());              // First needs the expression
Customer same = customers.First(adultWithMoney.AsSpecification());              // or a Specification<T>
```

`AsSpecification()` returns the same object when it is already a `Specification<T>`, and wraps its expression otherwise. The methods that accept specifications are described in [LINQ integration](../querying/linq.md).

## Filtering a list in memory

`Where(specification)` on a list calls `IsSatisfiedBy` for each element:

```csharp
List<Customer> list = [sara, omar];

Console.WriteLine(list.Where(adult).Single().Name);   // "Omar"
```

To pass the rule to an API that wants a `Func<T, bool>` or a `Predicate<T>`, use the method itself or a compiled delegate:

```csharp
Console.WriteLine(list.FindIndex(adult.IsSatisfiedBy));   // 1

Func<Customer, bool> predicate = adult.Compile();
Console.WriteLine(list.FirstOrDefault(predicate)?.Name);   // "Omar"
```

## Compiling and reuse

`IsSatisfiedBy` compiles the expression the first time and keeps the delegate. On every later call it asks `ToExpression()` again and reuses the delegate while the expression has the same structure. You do not need to do anything to get this.

State changes are still picked up:

- A specification that reads its own fields or a captured variable sees their current values.
- A specification that returns a different expression is recompiled.

```csharp
decimal threshold = 10000;
ISpecification<Customer> aboveThreshold = Spec.Where<Customer>(c => c.Balance >= threshold);

bool before = aboveThreshold.IsSatisfiedBy(omar);   // true

threshold = 50000;
bool after = aboveThreshold.IsSatisfiedBy(omar);    // false
```

When the same specification runs many times in a loop, `Cached()` and `Compile()` skip the repeated `ToExpression()` call. See [Performance](performance.md).

## Thread safety

You can share one specification between threads, for example in a `static readonly` field:

- The library's specifications do not change after they are created. `And`, `Or`, `Not` and the rest return new objects.
- Concurrent first calls may each compile the expression. The results are equivalent and one of them is kept.
- Your own state is your responsibility. If a lambda reads a variable that another thread changes, the usual rules for shared data apply.

## Null objects and null members

| Situation | Result in memory |
|-----------|------------------|
| `IsSatisfiedBy(null)` | The null is passed to your lambda. Reading a member throws `NullReferenceException`. `Spec.Any<T>()` still returns `true`. |
| A member on the path is null, as in `c.Email.Contains("@")` | `NullReferenceException`, as in any C# lambda |
| A nullable number is null, as in `c.Score >= 5` | `false`, the normal C# result |
| A null array or string in `Contains` or `SequenceEqual`, as in `c.Tags.Contains("vip")` | Treated as empty |

A database does not throw for null members: the row just does not match. To get the same result on both sides, put the null check in the rule:

```csharp
ISpecification<Customer> companyEmail = Spec.Where<Customer>(
    c => c.Email != null && c.Email.EndsWith("@example.com"));

bool hasCompanyEmail = companyEmail.IsSatisfiedBy(sara);   // false
```

## Edge cases and limits

- **A null array counts as empty only when the library evaluates.** `IsSatisfiedBy`, `Cached()`, `Trace` and the other in-memory features do this, also for an `Enumerable.Contains` you write yourself. `Compile()`, and `ToExpression()` used directly with LINQ to Objects, run the plain `Enumerable` call, which throws `ArgumentNullException` for a null array.

  ```csharp
  ISpecification<Customer> vip = Spec.Where<Customer>(c => c.Tags!.Contains("vip"));

  bool isVip = vip.IsSatisfiedBy(sara);   // false, Tags is null
  // vip.Compile()(sara) throws ArgumentNullException
  ```

- **A null list is not an empty one.** The rule above covers arrays and strings. A null `List<T>` throws.
- **Null specifications.** Converting a null `Specification<T>` to an expression throws `NullReferenceException`.
- **The delegate is reused only for exactly equal constants**: the same `Kind` for a `DateTime`, the same offset for a `DateTimeOffset`, the same decimal scale (`1.0m` is not `1.00m`), and bit-identical floating-point values. Reference-type constants must be the same instance. A difference costs a recompilation, never a wrong result.
- **String comparison differs between memory and SQL.** In memory, `==` on strings is case-sensitive. In a database the collation decides.

## See also

- [Combining](combining.md)
- [Performance](performance.md)
- [LINQ integration](../querying/linq.md)
- [Tracing](../explaining/tracing.md): why an object passed or failed
