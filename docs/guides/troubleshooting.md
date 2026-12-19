---
title: "Troubleshooting"
description: "Common errors when using specifications in queries, code, paging and filters, what each message means, and how to fix it."
---

Look up the message you got. The names in the samples are examples. The text of messages from Entity Framework Core can vary between its versions.

## Errors from database queries

To see the SQL of a query without running it, call `query.ToQueryString()`.

### "The LINQ expression ... could not be translated"

```text
InvalidOperationException: The LINQ expression 'DbSet<Customer>()
    .Where(c => Names.IsPartner(c.Name))' could not be translated.
```

**Meaning.** Entity Framework Core found code in the rule that it cannot turn into SQL. The message shows which part.

```csharp
using Masterly.Specification;

ISpecification<Customer> partner = Spec.Where<Customer>(c => Names.IsPartner(c.Name));
```

| In the rule | Instead |
|-------------|---------|
| Your own method or a computed property | Write the condition itself in the lambda, or map the method as a database function |
| `string.Equals` or `Contains` with a `StringComparison` | Compare directly and let the column's collation decide, or compare `ToLower()` of both sides |
| `ToString()` of an entity | Compare the members |
| `When(...).Otherwise(...)` | See [the next section](#when--otherwise-in-a-query) |
| `other.IsSatisfiedBy(c)` inside a lambda | See [below](#issatisfiedby-inside-another-lambda) |
| A scorecard bonus that calls code | See [Scorecards](../rules/scorecards.md) |

If a part of the rule really needs C#, split it. Filter in the database as far as possible, then in memory:

```csharp
List<Customer> partners = dbContext.Customers
    .Where(active)            // runs in the database
    .AsEnumerable()
    .Where(partner)           // runs in memory, on the rows that are left
    .ToList();
```

### When / Otherwise in a query

```text
InvalidOperationException: The LINQ expression 'DbSet<Customer>()
    .Where(c => Invoke(Func<Customer, bool>, c) ? c.Balance > 1000 : c.Age >= 18)' could not be translated.
```

**Meaning.** `When(...).Otherwise(...)` takes its condition as a compiled delegate, so a `ConditionalSpecification<T>` works only in memory. The `Invoke(Func<...>)` in the message is that delegate.

**Fix.** Make the condition a specification and join the two branches with `Implies` and `Or`:

```csharp
ISpecification<Customer> premium = Spec.Where<Customer>(c => c.IsPremium);
ISpecification<Customer> highBalance = Spec.Where<Customer>(c => c.Balance > 1000);
ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18);

// In memory only: the condition is a delegate
ISpecification<Customer> branching = PipelineExtensions
    .When<Customer>(c => c.IsPremium, highBalance)
    .Otherwise(adult);

// The same rule, translatable
ISpecification<Customer> translatable = premium.Implies(highBalance).And(premium.Or(adult));
```

`OnlyWhen` and `SkipWhen` do not have this limit. Their condition does not depend on the row, so it never reaches the database. See [Conditional rules](../conditions/conditional.md).

### IsSatisfiedBy inside another lambda

```text
InvalidOperationException: The LINQ expression 'DbSet<Customer>()
    .Where(c => @premium.IsSatisfiedBy(c))' could not be translated.
```

**Meaning.** `IsSatisfiedBy` runs compiled code. Inside a lambda, the database sees only a method call.

**Fix.** Combine the specifications. For a related object use `On`, and for a collection `ForAny`, `ForAll` or `ForNone`:

```csharp
// Not translatable: Spec.Where<Customer>(c => c.IsActive && premium.IsSatisfiedBy(c))
ISpecification<Customer> activePremium = Spec.Where<Customer>(c => c.IsActive).And(premium);

ISpecification<Address> inAmman = Spec.Where<Address>(a => a.City == "Amman");
ISpecification<Customer> livesInAmman = inAmman.On((Customer c) => c.Address!);
```

### array.Contains with C# 14 and EF Core 8

```text
InvalidOperationException: An exception was thrown while attempting to evaluate a LINQ query parameter expression.
 ---> ArgumentException: GenericArguments[1], 'System.ReadOnlySpan`1[System.String]', on
      'System.Linq.Expressions.Interpreter.FuncCallInstruction`2[T0,TRet]' violates the constraint of type 'TRet'.
```

**Meaning.** From C# 14, `names.Contains(c.Name)` on an **array** compiles to a method for spans. EF Core 8.0.14 and earlier cannot read that form. Later 8.0 releases, EF Core 10 and EF Core 11 can.

**When you see it.** The library rewrites the call when you pass a *specification* to a query, so `customers.Where(specification)` and `WithSpecification` work everywhere. You meet the error when the lambda reaches EF Core without passing through the library: a plain `customers.Where(c => names.Contains(c.Name))`, or `customers.Where(specification.ToExpression())` with a specification class of your own.

**Fix.** Any one of these:

- Update to the latest EF Core 8 release.
- Pass the specification, not its expression.
- Use a `List<T>` instead of an array, or write `Enumerable.Contains(names, c.Name)`.

The same `GenericArguments[1]` error appears when you call `Compile(preferInterpretation: true)` on such an expression yourself.

### Very long chains of conditions

```text
SqliteException: SQLite Error 1: 'Expression tree is too large (maximum depth 1000)'.
```

**Meaning.** The rule was translated, but the database refuses the statement. Here SQLite allows about 1,000 conditions in one chain. Other databases have limits of their own.

A related failure ends the whole process with `Stack overflow` and repeated `ExpressionEqualityComparer.GetHashCode` lines. That comes from Entity Framework Core, which walks an expression recursively. A chain that alternates `And` and `Or` a couple of thousand times is enough. The crash cannot be caught.

**Fix.** Chains this long usually compare one member with many values. Use one condition over a list:

```csharp
// Thousands of conditions
ISpecification<Customer> chain = Specifications.AnyOf(
    wantedIds.Select(id => Spec.Where<Customer>(c => c.Id == id)).ToArray());

// One condition over a list
ISpecification<Customer> list = Spec.Where<Customer>(c => wantedIds.Contains(c.Id));
```

If the conditions are really different, split them into several queries, or load a wider result and filter it in memory.

In memory, the library itself has no such limit. `IsSatisfiedBy`, `Compile` and `Cached` work with chains of 100,000 conditions.

## Errors from the compiler

### CS0121: the call is ambiguous

```text
error CS0121: The call is ambiguous between the following methods or properties:
'CustomerFinder.Find(ISpecification<Customer>)' and 'CustomerFinder.Find(Expression<Func<Customer, bool>>)'
```

**Meaning.** A class that derives from `Specification<T>` implements the interface *and* converts implicitly to an expression. If your method has an overload for each, both fit equally well.

**Fix.** Add a third overload for the class. The library does the same in its own methods:

```csharp
public class CustomerFinder
{
    public int Find(ISpecification<Customer> rule) => 1;
    public int Find(Expression<Func<Customer, bool>> rule) => 2;

    // Without this overload, finder.Find(new AdultCustomer()) does not compile.
    public int Find(Specification<Customer> rule) => 3;
}
```

If you cannot change the method, cast the argument: `finder.Find((ISpecification<Customer>)rule)`.

You get the same error for `Where`, `Any`, `All` or `Count` when your own code defines extension methods with the same signature as the library's. Remove yours.

### CS9260: feature 'extensions' is not available

**Meaning.** `a & b`, `|`, `^` and `!` on variables typed as `ISpecification<T>` need C# 14.

**Fix.** Set `<LangVersion>14</LangVersion>` or later, call `a.And(b)`, or write `a.AsSpecification() & b`. On variables typed as a specification class, the operators work in every C# version.

### CS9327: feature 'unions' is not available

**Meaning.** `PageRequest` is a union type. Passing a `KeysetPage` or an `OffsetPage` directly to `Page(...)` uses a conversion that needs C# 15.

**Fix.** Create the request explicitly:

```csharp
PageRequest next = new PageRequest(new KeysetPage(After: 120, Size: 20));   // any C# version

QuerySpecification<Customer> query = Spec.Query<Customer>()
    .OrderBy(c => c.Id)
    .Page(next);
```

For numbered pages, `Page(3, 20)` avoids the type altogether.

## Errors from ordering and paging

| Message | Cause | Fix |
|---------|-------|-----|
| `SeekAfter needs exactly one sort key. Call OrderBy or OrderByDescending first, with a key that is unique.` | `SeekAfter` or a `KeysetPage` without an ordering, or with a `ThenBy` | Call `OrderBy` before it, with one unique key such as `Id` |
| `The key to seek after must be a Int32, because that is the type of the sort key.` | The last key has another type than the sort key, or is null for a key that cannot be null | Pass the value of the sort key of the last row you showed |
| `A keyset position (SeekAfter or a KeysetPage) cannot be combined with SelectMany: ...` | The position refers to rows before flattening | Use `Skip` and `Take`, or an `OffsetPage` |
| `The page request is empty; create it from an OffsetPage or a KeysetPage.` | `default(PageRequest)`, often an unset parameter | Create a first page when the caller sends none |
| `pageNumber ('0') must be greater than or equal to '1'.` | Page numbers start at 1. The page size must be at least 1 too | Validate the request parameters |
| `Sorting by 'balance' is not allowed.` | The text passed to `OrderBy` names a member outside the allow-list | Return it as a bad request, or add the member |
| `'nope' is not a public property or field of Customer.` | Misspelled member in an ordering text | As above |

The first and third rows are `InvalidOperationException`. The page number is `ArgumentOutOfRangeException`. The others are `ArgumentException`. See [Paging](../querying/paging.md).

## Errors while evaluating in memory

### NullReferenceException in memory, but not in the database

**Meaning.** SQL skips a missing related row. C# throws when a lambda reads a member of null.

**Fix.** Check for null in the rule. The check is harmless in SQL:

```csharp
ISpecification<Customer> unsafeCity = Spec.Where<Customer>(c => c.Address!.City == "Amman");
ISpecification<Customer> safeCity = Spec.Where<Customer>(c => c.Address != null && c.Address.City == "Amman");
```

For filters from text or JSON, set `NullSafeNavigation`. See [Text filters](../dynamic/text-filters.md).

### Other messages

| Message | Cause and fix |
|---------|---------------|
| `Specification not started. Call Where() first.` | A builder from `Spec.For<T>()` started with `And`, `Or` or similar. Start with `Where` |
| `At least one specification is required.` | `Specifications.All` or `AnyOf` got an empty list. Decide what an empty list means: `Spec.Any<T>()` or `Spec.None<T>()` |
| `Count must be between 0 and 2.` | `Exactly`, `AtLeast` or `AtMost` asks for more than the number of specifications given |
| `... has 17 distinct conditions; logical analysis supports at most 16.` | `Analyze`, `IsEquivalentTo` and `Entails` build a truth table. Analyse smaller parts |
| `'...' cannot be expressed as a filter rule.` | The rule uses something a text or JSON filter cannot hold. See [Serializing specifications](../dynamic/serializing.md) |
| A `SpecificationParseException` | A text or JSON filter is wrong. See [Text filters](../dynamic/text-filters.md) and [JSON rules](../dynamic/json-rules.md) |

## Unexpected results without an error

**Everything matches.**

- A builder on which nothing was called builds a specification that matches everything.
- `OnlyWhen(false)` passes every object. It switches the rule off, not the result. To reject instead, combine with `Spec.None<T>()`.

**A builder groups conditions differently from C#.** `Spec.For<T>().Where(a).Or(b).And(c)` works strictly from left to right: `(a or b) and c`. Use `Group` or `OrGroup` for parentheses. `Describe()` shows what you built. See [Builder](../core/builder.md).

**A rule about time does not follow the clock.** The relative methods, such as `InThePast()`, read the clock at each evaluation. `Before(DateTime.UtcNow)` does not: you computed the value once. See [Dates and times](../conditions/dates-and-times.md).

**Rows with null appear in a negated filter.** `not (Score > 5)` is true for a missing score. Add a null check if you do not want them.

**The database and memory disagree about text.** In memory, `==` is case-sensitive. A database follows the collation of the column.

## Finding the part that fails

- `specification.Trace(obj)` shows each condition with the values it read. See [Tracing](../explaining/tracing.md).
- `specification.Describe()` and `ToTreeString()` show how the rule is built. See [Describing](../explaining/describing.md).
- For a query that does not translate, test the parts of the rule one at a time with `ToQueryString()`.

## See also

- [Entity Framework Core](../querying/entity-framework-core.md)
- [How it works](../reference/how-it-works.md)
- [Testing](testing.md)
