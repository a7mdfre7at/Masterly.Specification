---
title: "Counting: all, any, exactly N"
description: "Combine any number of specifications and say how many must be satisfied: all, any, none, exactly, at least or at most N."
sidebar_label: "Counting"
---

Some rules are about how many conditions hold, not which ones: "at least two of these three checks", "none of these flags". The `Specifications` class combines any number of specifications and applies that count.

```csharp
using Masterly.Specification;

public class Product
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public int Price { get; set; }
    public int Stock { get; set; }
}

ISpecification<Product> expensive = Spec.Where<Product>(p => p.Price > 200);
ISpecification<Product> electronics = Spec.Where<Product>(p => p.Category == "Electronics");
ISpecification<Product> lowStock = Spec.Where<Product>(p => p.Stock < 30);

ISpecification<Product> needsAttention = Specifications.AtLeast(2, expensive, electronics, lowStock);

Product laptop = new() { Name = "Laptop", Category = "Electronics", Price = 900, Stock = 100 };
Product desk = new() { Name = "Desk", Category = "Furniture", Price = 350, Stock = 80 };

Console.WriteLine(needsAttention.IsSatisfiedBy(laptop));   // True
Console.WriteLine(needsAttention.IsSatisfiedBy(desk));     // False
```

With specification classes, the count gets a class of its own too. Derive from `AtLeastSpecification<T>` and pass the parts to its constructor:

```csharp
using System.Linq.Expressions;

public class ExpensiveProduct : Specification<Product>
{
    public override Expression<Func<Product, bool>> ToExpression() => p => p.Price > 200;
}

public class ElectronicsProduct : Specification<Product>
{
    public override Expression<Func<Product, bool>> ToExpression() => p => p.Category == "Electronics";
}

public class LowStockProduct : Specification<Product>
{
    public override Expression<Func<Product, bool>> ToExpression() => p => p.Stock < 30;
}

public class NeedsAttention() : AtLeastSpecification<Product>(2,
    new ExpensiveProduct(), new ElectronicsProduct(), new LowStockProduct());
```

```csharp
Console.WriteLine(new NeedsAttention().IsSatisfiedBy(laptop));   // True
Console.WriteLine(new NeedsAttention().IsSatisfiedBy(desk));     // False
```

## The methods

| Method | Satisfied when | Returns |
|--------|----------------|---------|
| `Specifications.All(specs)` | every specification is satisfied | `AllSpecification<T>` |
| `Specifications.AnyOf(specs)` | at least one is satisfied | `AnyOfSpecification<T>` |
| `Specifications.NoneOf(specs)` | none is satisfied | `NotSpecification<T>` around an `AnyOfSpecification<T>` |
| `Specifications.Exactly(n, specs)` | exactly `n` are satisfied | `ExactlySpecification<T>` |
| `Specifications.AtLeast(n, specs)` | `n` or more are satisfied | `AtLeastSpecification<T>` |
| `Specifications.AtMost(n, specs)` | `n` or fewer are satisfied | `AtMostSpecification<T>` |

The methods are typed `ISpecification<T>`. Each has two overloads: separate arguments, or any `IEnumerable<ISpecification<T>>`. All of them work in memory and translate to SQL.

```csharp
ISpecification<Product> all = Specifications.All(expensive, electronics, lowStock);
ISpecification<Product> any = Specifications.AnyOf(expensive, electronics, lowStock);
ISpecification<Product> none = Specifications.NoneOf(expensive, electronics);
ISpecification<Product> exactlyOne = Specifications.Exactly(1, expensive, electronics, lowStock);
ISpecification<Product> atMostOne = Specifications.AtMost(1, expensive, electronics, lowStock);

bool one = exactlyOne.IsSatisfiedBy(desk);         // true
bool oneOrNone = atMostOne.IsSatisfiedBy(laptop);  // false
```

## Building a list at run time

The collection overload fits filters that depend on user input:

```csharp
string[] keywords = ["desk", "lamp", "chair"];

ISpecification<Product> anyKeyword = Specifications.AnyOf(
    keywords.Select(word => Spec.Where<Product>(p => p.Name.ToLower().Contains(word))));

bool found = anyKeyword.IsSatisfiedBy(desk);   // true
```

The list must not be empty. If it can be, decide what "no conditions" means for your case:

```csharp
List<ISpecification<Product>> filters = [];

ISpecification<Product> filter = filters.Count == 0
    ? Spec.Any<Product>()
    : Specifications.All(filters);
```

## The SQL it produces

`All`, `AnyOf` and `NoneOf` become ordinary `AND` / `OR` conditions. `Exactly`, `AtLeast` and `AtMost` add up one `CASE` per specification:

```csharp
// db.Products is a DbSet<Product> from your application
IQueryable<string> query = db.Products
    .Where(needsAttention)
    .Select(p => p.Name);
```

```sql
SELECT [p].[Name]
FROM [Products] AS [p]
WHERE 0 + CASE
    WHEN [p].[Price] > 200 THEN 1
    ELSE 0
END + CASE
    WHEN [p].[Category] = N'Electronics' THEN 1
    ELSE 0
END + CASE
    WHEN [p].[Stock] < 30 THEN 1
    ELSE 0
END >= 2
```

A database usually cannot use an index for such a sum. On a large table, add a selective condition with `And` in front of it.

## Using the classes directly

The classes are public, so you can derive from them or read what they contain. Each has the same two constructors as its factory method.

| Member | On | Value |
|--------|----|-------|
| `Specifications` | all five classes | The specifications, as an `IReadOnlyList<ISpecification<T>>` |
| `Count` | `ExactlySpecification<T>`, `AtLeastSpecification<T>`, `AtMostSpecification<T>` | The number passed as `n` |

```csharp
public class SuspiciousProduct() : AtLeastSpecification<Product>(2,
    Spec.Where<Product>(p => p.Price > 5000),
    Spec.Where<Product>(p => p.Stock > 1000),
    Spec.Where<Product>(p => p.Category == ""));
```

```csharp
SuspiciousProduct suspicious = new();

Console.WriteLine($"{suspicious.Count} of {suspicious.Specifications.Count}");   // "2 of 3"
```

When the conditions are not equally important, use a [scorecard](../rules/scorecards.md), which gives each one a weight.

## Edge cases and limits

| Input | Result |
|-------|--------|
| A null collection | `ArgumentNullException` |
| An empty collection | `ArgumentException`: "At least one specification is required." |
| `n` below 0 or above the number of specifications | `ArgumentOutOfRangeException` |
| A null element in the collection | Not checked when you create it. The first evaluation throws `NullReferenceException`. |
| `AtLeast(0, ...)` | Always satisfied |

**How the parts are evaluated in memory.** `All` and `AnyOf` evaluate from left to right and stop as soon as the answer is known. `Exactly`, `AtLeast` and `AtMost` evaluate every specification and count the results of each one's own `IsSatisfiedBy`. A part that changes over time is therefore always read in its current form.

### Very long lists

- `All` and `AnyOf` join their operands as a balanced tree. The expression of `AnyOf(a, b, c, d)` is `(a || b) || (c || d)`, not `((a || b) || c) || d`. The result and the order of evaluation are the same, and lists of 100,000 operands and more compile and evaluate without a stack overflow.
- `Exactly`, `AtLeast`, `AtMost` and scorecard thresholds support lists of that size too. This includes using them on a collection with [`ForAny`, `ForAll` or `ForNone`](../conditions/related-objects.md), and in `Timeline`, `NextChange` and `UpcomingChanges`.
- `Exactly`, `AtLeast` and `AtMost` let each part compile its own delegate on first use. Over about 100,000 parts the first `IsSatisfiedBy` takes tens of seconds. Use [`Compile()` or `Cached()`](performance.md) for lists that long: they compile one expression for the whole list.

Databases have their own limits on the size of a query, and usually reach them long before the library does. For "the value is in this long list", use [`In`](../conditions/properties.md) or `ids.Contains(x.Id)` instead of thousands of specifications.

## See also

- [Combining](combining.md): operators for two specifications, and long `And` / `Or` chains
- [Scorecards](../rules/scorecards.md): weighted conditions
- [Policies](../rules/policies.md): check many rules and report each violation
