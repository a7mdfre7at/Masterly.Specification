---
title: "Property conditions"
description: "Ready-made comparisons for a single property: equality, ranges, lists of values, strings and collections."
---

`Property<T>.For(...)` selects one property and offers the comparisons that fit its type. It reads well for simple rules, saves you from writing null checks for ordering, and lets you build a condition from values you only know at run time.

```csharp
using Masterly.Specification;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public int Age { get; set; }
    public int? Score { get; set; }
    public CustomerLevel Level { get; set; }
    public DateTime CreatedAt { get; set; }
    public List<Order> Orders { get; set; } = [];
}

public class Order
{
    public int Id { get; set; }
    public int Total { get; set; }
}

public enum CustomerLevel { Basic, Silver, Gold }

ISpecification<Customer> workingAge = Property<Customer>.For(c => c.Age).InRange(18, 65);

Customer sara = new() { Name = "Sara", Email = "sara@example.com", Age = 30, Level = CustomerLevel.Gold };
Console.WriteLine(workingAge.IsSatisfiedBy(sara));   // True
```

`For` returns a `PropertySpecification<T, TProperty>`. It is a builder, not a specification. Each comparison returns an `ISpecification<T>` that you can [combine](../core/combining.md), and you can call several on the same builder:

```csharp
PropertySpecification<Customer, int> age = Property<Customer>.For(c => c.Age);

ISpecification<Customer> reducedPrice = age.LessThan(18).Or(age.GreaterThanOrEqual(65));
```

The selector can follow a path, as in `Property<Customer>.For(c => c.Name.Length)` or `For(o => o.Customer.Name)`.

Every comparison on this page translates to SQL, with the exceptions listed under [Edge cases and limits](#edge-cases-and-limits).

## In a specification class

A class can write the comparison as a lambda, or keep a ready-made condition in a field:

```csharp
using System.Linq.Expressions;

public class WorkingAge : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18 && c.Age <= 65;
}

public class EmailAtDomain(string domain) : Specification<Customer>
{
    private readonly ISpecification<Customer> _rule =
        Property<Customer>.For(c => c.Email).IsNotNull()
            .And(Property<Customer>.For(c => c.Email!).EndsWith("@" + domain));

    public override Expression<Func<Customer, bool>> ToExpression() => _rule.ToExpression();
}
```

```csharp
ISpecification<Customer> colleague = new WorkingAge().And(new EmailAtDomain("example.com"));

Console.WriteLine(colleague.IsSatisfiedBy(sara));   // True
```

The rest of this page uses the fluent form. Each condition fits into such a field.

## Any type

| Method | Satisfied when the property |
|--------|------------------------------|
| `EqualTo(value)` | equals the value |
| `NotEqualTo(value)` | does not equal the value |
| `IsNull()` | is null. Never satisfied for a non-nullable value type. |
| `IsNotNull()` | is not null. Always satisfied for a non-nullable value type. |
| `In(values)` | is one of the values |
| `NotIn(values)` | is none of the values |
| `Matches(predicate)` | satisfies a lambda on the property value |

`In` and `NotIn` accept separate arguments or an `IEnumerable<TProperty>`. The values are copied when you call the method, so later changes to your list have no effect. An empty list means that `In` is never satisfied and `NotIn` always is.

```csharp
ISpecification<Customer> gold = Property<Customer>.For(c => c.Level).EqualTo(CustomerLevel.Gold);
ISpecification<Customer> noEmail = Property<Customer>.For(c => c.Email).IsNull();
ISpecification<Customer> milestone = Property<Customer>.For(c => c.Age).In(18, 21, 30);
ISpecification<Customer> roundAge = Property<Customer>.For(c => c.Age).Matches(value => value % 10 == 0);

bool isGold = gold.IsSatisfiedBy(sara);              // true
bool hasNoEmail = noEmail.IsSatisfiedBy(sara);       // false
bool isMilestone = milestone.IsSatisfiedBy(sara);    // true
bool isRound = roundAge.IsSatisfiedBy(sara);         // true
```

## Ordered types

These methods are available when the property type implements `IComparable<TProperty>`: numbers, `DateTime`, `Guid`, `string` and others.

| Method | Satisfied when the property is |
|--------|---------------------------------|
| `GreaterThan(value)` | greater than the value |
| `GreaterThanOrEqual(value)` | greater than or equal to the value |
| `LessThan(value)` | less than the value |
| `LessThanOrEqual(value)` | less than or equal to the value |
| `InRange(min, max)` | between the two, including both ends |
| `InRangeExclusive(min, max)` | between the two, without the ends |
| `OutsideRange(min, max)` | below `min` or above `max`. The ends are not outside. |

```csharp
ISpecification<Customer> inclusive = age.InRange(18, 30);
ISpecification<Customer> exclusive = age.InRangeExclusive(18, 30);
ISpecification<Customer> outside = age.OutsideRange(18, 30);

bool atTheEdge = inclusive.IsSatisfiedBy(sara);         // true
bool strictlyInside = exclusive.IsSatisfiedBy(sara);    // false
bool isOutside = outside.IsSatisfiedBy(sara);           // false
```

Strings are ordered with `string.Compare` in memory, and by the collation of the column in a database:

```csharp
ISpecification<Customer> aToM = Property<Customer>.For(c => c.Name).InRange("A", "M");

bool firstHalf = aToM.IsSatisfiedBy(sara);   // false
```

For dates relative to now ("within the last 30 days", "in the past"), use [`Temporal<T>`](dates-and-times.md).

## Strings

| Method | Satisfied when the string |
|--------|----------------------------|
| `StartsWith(value)` | starts with the value |
| `EndsWith(value)` | ends with the value |
| `Contains(value)` | contains the value |
| `EqualsIgnoreCase(value)` | equals the value, ignoring case |
| `ContainsIgnoreCase(value)` | contains the value, ignoring case |
| `IsNullOrEmpty()` | is null or `""` |
| `IsNotNullOrEmpty()` | has at least one character |
| `IsNullOrWhiteSpace()` | is null, `""` or only white space |
| `HasContent()` | has at least one character that is not white space |
| `HasLength(length)` | has exactly this many characters |
| `HasLengthBetween(min, max)` | has between `min` and `max` characters, including both |

```csharp
ISpecification<Customer> exampleAddress = Property<Customer>.For(c => c.Email!).EndsWith("@example.com");
ISpecification<Customer> namedSara = Property<Customer>.For(c => c.Name).EqualsIgnoreCase("SARA");
ISpecification<Customer> shortName = Property<Customer>.For(c => c.Name).HasLengthBetween(2, 10);

bool hasExampleAddress = exampleAddress.IsSatisfiedBy(sara);   // true
bool isSara = namedSara.IsSatisfiedBy(sara);                   // true
bool hasShortName = shortName.IsSatisfiedBy(sara);             // true
```

> **Note:** The string methods are declared for `string`. For a property of type `string?`, write `c => c.Email!` to avoid a nullability warning.

## Collections

Select the collection as `IEnumerable<TElement>`. The type argument is required, because the C# compiler cannot infer the element type from a `List<Order>`:

```csharp
PropertySpecification<Customer, IEnumerable<Order>> orders =
    Property<Customer>.For<IEnumerable<Order>>(c => c.Orders);

ISpecification<Customer> newCustomer = orders.IsEmpty();
ISpecification<Customer> regular = orders.HasMinCount(5);
ISpecification<Customer> bigSpender = orders.Any(o => o.Total > 500);
```

| Method | Satisfied when the collection |
|--------|--------------------------------|
| `Contains(value)` | contains the element |
| `IsEmpty()` | has no elements |
| `IsNotEmpty()` | has at least one element |
| `HasCount(count)` | has exactly this many elements |
| `HasMinCount(minCount)` | has this many elements or more |
| `HasMaxCount(maxCount)` | has this many elements or fewer |
| `Any(predicate)` | has at least one element that satisfies the lambda |
| `All(predicate)` | has only elements that satisfy the lambda. An empty collection satisfies it. |

`Any` and `All` take a lambda or a `Specification<TElement>`. To apply an `ISpecification<TElement>` to a collection, use [`ForAny` and `ForAll`](related-objects.md).

## The SQL it produces

```csharp
// db.Customers is a DbSet<Customer> from your application
IQueryable<string> names = db.Customers
    .Where(milestone.And(namedSara).And(bigSpender))
    .Select(c => c.Name);
```

```sql
SELECT [c].[Name]
FROM [Customers] AS [c]
WHERE [c].[Age] IN (18, 21, 30) AND LOWER([c].[Name]) = N'sara' AND EXISTS (
    SELECT 1
    FROM [Order] AS [o]
    WHERE [c].[Id] = [o].[CustomerId] AND [o].[Total] > 500)
```

The values you pass are part of the expression, so they appear in the SQL text. If the same rule runs with many different values, a [parameterized specification](parameterized.md) sends them as query parameters and lets the database reuse its plan.

## Edge cases and limits

### Null values

| Property is null | In memory | In SQL |
|------------------|-----------|--------|
| Ordering and range methods on a `string` | Not satisfied | Not satisfied |
| `StartsWith`, `EndsWith`, `Contains`, `EqualsIgnoreCase`, `ContainsIgnoreCase`, `HasLength`, `HasLengthBetween` | `NullReferenceException` | Not satisfied |
| `IsNullOrEmpty`, `HasContent` and the other emptiness checks | Handled | Handled |
| Collection methods on a null collection | `ArgumentNullException`. `Contains` on an array is not satisfied. | Does not apply to navigations |

To make a text check safe in memory, put a null check first:

```csharp
ISpecification<Customer> safe = Property<Customer>.For(c => c.Email).IsNotNull().And(exampleAddress);

bool result = safe.IsSatisfiedBy(new Customer());   // false
```

Null **arguments** throw `ArgumentNullException` for the selector, the list of `In` and `NotIn`, the predicate of `Matches`, and the value of `StartsWith`, `EndsWith`, `Contains` and `ContainsIgnoreCase`. A null value is accepted by `EqualTo` and `NotEqualTo`, where it means a null check.

### Types

- **Nullable numbers and dates** (`int?`, `DateTime?`) and **enums** do not implement `IComparable<T>` for their own type, so the ordering methods are not available. Use `Matches`:

  ```csharp
  ISpecification<Customer> highScore = Property<Customer>.For(c => c.Score).Matches(score => score >= 80);

  bool hasHighScore = highScore.IsSatisfiedBy(sara);   // false, Score is null
  ```

- **Other types with `IComparable<T>` but no comparison operators** are compared with `CompareTo`. For reference types other than `string`, `Comparer<T>.Default` is used. It orders null before every value, and it works in memory only.
- **Structs without an `==` operator** cannot be used with `EqualTo` and `NotEqualTo`: the call throws `InvalidOperationException`. Add the operator, or use `In(value)`, which calls `Equals`.

### Upper and lower case

- `EqualsIgnoreCase` and `ContainsIgnoreCase` compare with `ToLower()` on both sides. In memory that follows the current culture. In SQL it becomes `LOWER(...)`, which usually prevents the use of an index.
- The other string methods are case-sensitive in memory. In a database, the collation decides.

### Reusing a lambda or a builder

You can use one lambda as a specification and again as the predicate of `Any` or `All`, and one builder for both a collection and the predicate on it. This comes up with self-referencing types:

```csharp
PropertySpecification<Employee, bool> isSenior = Property<Employee>.For(e => e.IsSenior);
PropertySpecification<Employee, IEnumerable<Employee>> reports =
    Property<Employee>.For<IEnumerable<Employee>>(e => e.Reports);

ISpecification<Employee> senior = isSenior.EqualTo(true);
ISpecification<Employee> seniorLeadingSeniors = senior.And(reports.Any(senior.ToExpression()));

Employee lead = new() { IsSenior = true, Reports = [new() { IsSenior = true }] };
bool leads = seniorLeadingSeniors.IsSatisfiedBy(lead);   // true
```

```csharp
public class Employee
{
    public int Id { get; set; }
    public bool IsSenior { get; set; }
    public List<Employee> Reports { get; set; } = [];
}
```

The library gives the outer lambda a new parameter when the two would clash, so the result still evaluates correctly and translates to SQL, in any order of `And` and `Or`. Do not rely on the result having the same `ParameterExpression` object as your lambda.

## See also

- [Dates and times](dates-and-times.md)
- [Related objects and collections](related-objects.md): apply a whole specification to a property or a collection
- [Fluent builder](../core/builder.md): the same rules written as lambdas
