---
title: "Query Specifications"
description: "Describe a whole query as one reusable object: filter, search, related data, ordering, paging and projection."
---

A plain specification answers "does this item match?". A real query also says what to search for, what related data to load, in what order, which page, and which columns. A `QuerySpecification<T>` holds all of that in one object that you can name, reuse, test in memory and run against a database.

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Masterly.Specification;

List<Product> products =
[
    new("Laptop", "Computers", 1200, 5),
    new("Lamp", "Home", 40, 12),
    new("Label printer", "Office", 150, 0),
    new("Table", "Home", 300, 2)
];

QuerySpecification<Product> query = Spec.Query<Product>()
    .Where(p => p.Stock > 0)
    .SearchFor("la", p => p.Name)
    .OrderByDescending(p => p.Price)
    .Take(10);

foreach (Product product in query.Evaluate(products))
    Console.WriteLine($"{product.Name}: {product.Price}");

Console.WriteLine(query.Describe());

public record Product(string Name, string Category, decimal Price, int Stock);
```

```text
Laptop: 1200
Lamp: 40
WHERE Stock > 0 SEARCH (Name LIKE '%la%') ORDER BY Price DESC TAKE 10
```

The same object runs against a database with the [Entity Framework Core package](./entity-framework-core.md).

## Two ways to write one

Build it fluently with `Spec.Query<T>()`, as above, or derive a class and describe the query in its constructor. The class gives the query a name:

```csharp
public class ProductsInCategory : QuerySpecification<Product>
{
    public ProductsInCategory(string category, int page)
    {
        Where(new InStockSpecification());
        Where(p => p.Category == category);
        OrderBy(p => p.Name);
        Page(page, 20);
    }
}

public class InStockSpecification : Specification<Product>
{
    public override Expression<Func<Product, bool>> ToExpression() => p => p.Stock > 0;
}
```

Inside the constructor you can call the methods directly or through the `Query` property (`Query.Where(...)`). Both do the same.

The fluent methods change the specification they are called on and return it. To branch from a shared one, take a copy first with [`Clone()`](#copying-and-combining).

## Optional parts

Most methods take an optional `condition`. When it is false, the call does nothing. This keeps optional filters on one line:

```csharp
decimal? maxPrice = null;
bool sortByPrice = true;

QuerySpecification<Product> query = Spec.Query<Product>()
    .Where(p => p.Price <= maxPrice, condition: maxPrice.HasValue)
    .OrderBy(p => p.Price, condition: sortByPrice);
```

| Takes `condition` | Does not |
|---|---|
| `Where`, `Search`, `OrderBy`, `OrderByDescending`, `ThenBy`, `ThenByDescending`, `Skip`, `Take`, `Include`, the tracking methods, `AsSplitQuery`, `IgnoreQueryFilters`, `IgnoreAutoIncludes`, `TagWith`, `WithCacheKey` | `SearchFor` (a blank term already does nothing), `OrderBy` with text, `Page`, `SeekAfter`, `ThenInclude`, `EnableCache`, `CacheFor`, `PostProcess`, `Select`, `SelectMany` |

## Filtering

`Where` takes a lambda or any specification. Composed and named specifications, policies and filters parsed from text all fit. Several `Where` calls are combined with AND.

```csharp
ISpecification<Product> affordable = Spec.Where<Product>(p => p.Price < 500);

QuerySpecification<Product> query = Spec.Query<Product>()
    .Where(new InStockSpecification())
    .Where(affordable.Or(Spec.Where<Product>(p => p.Category == "Office")));
```

A query without a filter matches every item.

## Searching

`SearchFor` is for text typed by a user. It matches items where any of the given members contains the text:

```csharp
string? searchBoxText = "100%";

QuerySpecification<Customer> query = Spec.Query<Customer>()
    .SearchFor(searchBoxText, c => c.Name, c => c.Email);
```

- `%`, `_` and `[` in the text are ordinary characters, not wildcards.
- The text is trimmed. When it is null or blank, nothing is added.
- Each `SearchFor` call is a group of its own, so two calls must both match.
- Calling it without a member throws `ArgumentException`.

`Search` gives you the SQL `LIKE` pattern itself: `%` is any run of characters and `_` is one character. Searches that share a `group` are alternatives, and every group must match. The default group is 1.

```csharp
QuerySpecification<Customer> query = Spec.Query<Customer>()
    .Search(c => c.Name, "A%", group: 1)             // name starts with A
    .Search(c => c.Email, "%@example.com", group: 1) //   OR the email is at example.com
    .Search(c => c.Address!.City, "%man", group: 2); // AND the city ends with "man"
```

### LikePattern

`LikePattern` builds escaped patterns for `Search`, and matches them in memory.

| Member | What it does | Example |
|---|---|---|
| `Contains(term)` | Pattern for "contains the term" | `100%` gives `%100\%%` |
| `StartsWith(term)` | Pattern for "starts with the term" | `a_b` gives `a\_b%` |
| `EndsWith(term)` | Pattern for "ends with the term" | `x[1]` gives `%x\[1]` |
| `Escape(text)` | Escapes `%`, `_`, `[` and `\` | `a\b` gives `a\\b` |
| `IsMatch(input, pattern)` | Matches in memory, ignoring case | `"Alice"`, `"a%"` gives true |
| `IsMatch(input, pattern, ignoreCase)` | The same, with the choice of case | with `false`, the line above gives false |
| `EscapeCharacter` | The escape character | `\` |

A null input never matches, and neither does a pattern that ends in a lone escape character.

## Related data

`Include` asks for navigations to be loaded with each item, and `ThenInclude` continues from the last one:

```csharp
bool withAddress = false;

QuerySpecification<Customer> query = Spec.Query<Customer>()
    .Include(c => c.Orders).ThenInclude(o => o.Items)      // a chain of navigations
    .Include(c => c.Orders.Where(o => o.Total > 100))      // a filtered collection
    .Include("Orders.Items")                               // a path given as text
    .Include(c => c.Address, condition: withAddress);      // skipped here
```

When an `Include` is skipped by its condition, the `ThenInclude` calls chained to it are dropped with it. Includes are applied by a provider package. In memory they are ignored, because the objects are already there.

## Ordering

`OrderBy` and `OrderByDescending` replace any earlier ordering. `ThenBy` and `ThenByDescending` add tie-breakers.

```csharp
QuerySpecification<Product> query = Spec.Query<Product>()
    .OrderBy(p => p.Category)
    .ThenByDescending(p => p.Price);
```

When an `OrderBy` is skipped by its condition, the earlier ordering stays and the `ThenBy` calls chained to it are skipped too.

Ordering can also come from text, which suits the sort parameter of an API. When the text comes from a caller you do not control, list the members it may use:

```csharp
QuerySpecification<Product> trusted = Spec.Query<Product>().OrderBy("category, price desc");

string sortParameter = "price desc";
QuerySpecification<Product> safe = Spec.Query<Product>()
    .OrderBy(sortParameter, "Name", "Price", "Category");
```

- Names are matched without regard to case, and may be dotted paths such as `Address.City`.
- The direction is `asc`, `ascending`, `desc` or `descending`. Without one, the order is ascending.
- `ArgumentException` is thrown for an unknown member, a member that is not allowed, any other direction, and blank text. Null text throws its subclass `ArgumentNullException`, so check an optional parameter before you pass it on.

For `Skip`, `Take`, `Page` and `SeekAfter`, see [Paging](./paging.md).

## Projection

`Select` produces a `QuerySpecification<T, TResult>`, and `SelectMany` does so with a flattened collection. The chain can continue after them and stays projected:

```csharp
QuerySpecification<Product, string> names = Spec.Query<Product>()
    .Where(new InStockSpecification())
    .Select(p => p.Name)
    .OrderBy(p => p.Price)
    .Take(10);

QuerySpecification<Customer, Order> orders = Spec.Query<Customer>()
    .Where(c => c.IsActive)
    .OrderBy(c => c.Name)
    .SelectMany(c => c.Orders)
    .Take(10); // ten orders, not the orders of ten customers
```

For a named projection, derive from `QuerySpecification<T, TResult>` and call `Select` or `SelectMany` in the constructor:

```csharp
public record ProductSummary(string Name, decimal Price);

public class ProductSummaries : QuerySpecification<Product, ProductSummary>
{
    public ProductSummaries()
    {
        Where(p => p.Stock > 0);
        OrderBy(p => p.Name);
        Select(p => new ProductSummary(p.Name, p.Price));
    }
}
```

A specification has one projection. Inside such a class, calling `Select` after `SelectMany`, or the other way around, throws `InvalidOperationException`. So does running one that never set a projection.

## Copying and combining

| Method | What it does |
|---|---|
| `Clone()` | Returns an independent copy, with the projection if there is one |
| `WithProjectionOf(projection)` | Combines this specification's filter, ordering and paging with another one's projection, and changes neither |
| `ToSpecification()` | Returns the filter and the searches as a plain `ISpecification<T>` |

```csharp
QuerySpecification<Product> filter = Spec.Query<Product>().Where(p => p.Category == "Home");
QuerySpecification<Product, ProductSummary> result = filter.WithProjectionOf(new ProductSummaries());

ISpecification<Product> home = filter.ToSpecification();
```

Note that `Include` and `Select` return new objects that share the state of the specification they came from. Adding a filter to the projected one also changes the original. Call `Clone()` first when you need both.

## Running it

| Call | Runs on | Result |
|---|---|---|
| `query.Evaluate(items)`, `query.Apply(items)` | a sequence in memory | The whole query |
| `query.IsSatisfiedBy(item)` | one object | Filter and searches only |
| `query.ToPagedResult(items)` | memory or `IQueryable<T>` | One page and the total, see [Paging](./paging.md) |
| `source.Apply(query)`, `query.Apply(source)` | `IQueryable<T>` | The query, built from the standard LINQ operators |
| `source[query]` | `IQueryable<T>` | The same as an indexer, C# 15 and later |
| `query.ApplyCriteria(source)` | `IQueryable<T>` | Filter and searches only, for a count |

```csharp
IQueryable<Product> source = products.AsQueryable();
QuerySpecification<Product> query = new ProductsInCategory("Home", page: 1);

IQueryable<Product> result = source.Apply(query);
IQueryable<Product> matching = query.ApplyCriteria(source);
bool passes = query.IsSatisfiedBy(products[0]);
```

`Apply` on an `IQueryable<T>` knows the standard LINQ operators only. It leaves out includes and the other provider options, and it searches with `LikePattern`, which a database provider cannot translate. With Entity Framework Core, use [`WithSpecification` or `ToListAsync`](./entity-framework-core.md) instead.

## Options for the provider and the cache

These are recorded on the specification. A provider package, or your own code, acts on them.

| Method | Purpose |
|---|---|
| `AsNoTracking()`, `AsNoTrackingWithIdentityResolution()`, `AsTracking()` | Change tracking of the results. The last call wins. |
| `AsSplitQuery()` | Load included collections with separate queries |
| `IgnoreQueryFilters()` | Bypass global query filters such as soft delete |
| `IgnoreAutoIncludes()` | Leave out navigations that the model loads automatically |
| `TagWith(tag)` | Write a comment into the SQL. Several tags keep their order. |
| `WithCacheKey(key)` | Record the key to cache the results under |
| `EnableCache(name, args...)` | The same, with a key built from a name and values |
| `CacheFor(duration)` | Record how long cached results stay valid. The duration must be positive. |

The library caches nothing itself. [Extending evaluation](./extending-evaluation.md) shows how to read these values.

```csharp
QuerySpecification<Product> query = Spec.Query<Product>()
    .EnableCache("products", "Home", 2)  // CacheKey is "products-Home-2"
    .CacheFor(TimeSpan.FromMinutes(5));
```

## Post-processing

`PostProcess` registers a function that runs in memory over the results, for work the database cannot do. Projected specifications use `PostProcessResults`, which receives the projected items.

```csharp
QuerySpecification<Product> query = Spec.Query<Product>()
    .OrderBy(p => p.Name)
    .PostProcess(items => items.DistinctBy(p => p.Category));

QuerySpecification<Product, string> names = Spec.Query<Product>()
    .Select(p => p.Name)
    .PostProcessResults(items => items.Select(name => name.ToUpperInvariant()));
```

It runs on every path that returns results. `Apply` on an `IQueryable<T>`, `WithSpecification` and counts only build or count a query, so they do not run it. A second call replaces the first function. A projected query does not run a function registered with `PostProcess`.

## Describing a query for logs

`Describe()`, which is also `ToString()`, writes the query in words:

```csharp
string text = Spec.Query<Customer>()
    .Where(c => c.Balance > 0)
    .SearchFor("L", c => c.Name, c => c.Email)
    .Include(c => c.Orders).ThenInclude(o => o.Items)
    .OrderByDescending(c => c.Balance)
    .Skip(10).Take(5)
    .Describe();
```

```text
WHERE Balance > 0 SEARCH (Name LIKE '%L%' OR Email LIKE '%L%') INCLUDE Orders.Items ORDER BY Balance DESC SKIP 10 TAKE 5
```

An empty specification is described as `ALL`. The text contains the values of the query, so take care with personal data.

## Edge cases and limits

- **Case in searches.** `LikePattern.IsMatch` ignores case for all letters, as SQL Server's case-insensitive collations do. SQLite ignores case for ASCII letters only, and PostgreSQL `LIKE` is case-sensitive. For non-ASCII text (`'élodie'` against `'Élodie'`), or for any text on PostgreSQL, in-memory results can differ from the database.
- **Escaped characters.** `[` is escaped because it starts a character class on SQL Server. A database that rejects an escape character before anything other than a wildcard rejects these patterns.
- **Older C# versions.** Before C# 13, the default for .NET 8 is C# 12, methods with an open-ended list need a collection expression: `SearchFor(text, [c => c.Name, c => c.Email])`, `OrderBy(sort, ["Name", "Price"])`, `OrderBy("name", [])` and `EnableCache("products", ["Home", 2])`.
- **Switches stay on.** `AsSplitQuery`, `IgnoreQueryFilters` and `IgnoreAutoIncludes` only turn an option on. Passing `condition: false` later does not turn it off again.
- **`SelectMany` and keyset paging** cannot be combined, see [Paging](./paging.md).

## See also

- [Paging](./paging.md)
- [Repositories](./repositories.md)
- [Entity Framework Core](./entity-framework-core.md)
- [Extending evaluation](./extending-evaluation.md)
- [Text filters](../dynamic/text-filters.md): filters that arrive as text
