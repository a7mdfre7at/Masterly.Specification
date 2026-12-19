---
title: "Paging"
description: "Return one page of results by number or by position, with the total count, and keep the order stable in SQL and in memory."
---

Long lists are returned one page at a time. A [query specification](./query-specifications.md) supports two styles. Offset paging asks for page 3 and skips the rows before it. Keyset paging asks for the rows after the last one you have seen, so its cost does not grow with how deep the page is.

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Masterly.Specification;

List<Order> orders = [.. Enumerable.Range(1, 5).Select(id => new Order(id, id * 10m))];

PagedResult<Order> page = Spec.Query<Order>()
    .OrderBy(o => o.Id)
    .Page(pageNumber: 2, pageSize: 2)
    .ToPagedResult(orders);

Console.WriteLine(string.Join(", ", page.Items.Select(o => o.Id)));
Console.WriteLine($"Page {page.PageNumber} of {page.TotalPages}, {page.TotalCount} orders");

public record Order(int Id, decimal Total);
```

```text
3, 4
Page 2 of 3, 5 orders
```

| | Offset | Keyset |
|---|---|---|
| Methods | `Page(number, size)`, `Skip`, `Take` | `SeekAfter(lastKey)` with `Take` |
| Jump to any page | yes | no, only to the next one |
| Cost of a deep page | grows with the rows skipped | stays the same |
| Rows added or removed between requests | can repeat or hide rows | do not shift the position |
| Ordering | any | exactly one key, which should be unique |
| With `SelectMany` | yes | no |

## Keep the order stable

A page only means something when the order is fully decided. Without an ordering, or when several rows share a sort key, a database may return the rows in a different order for each page, so a row can appear twice or not at all. End the ordering with a unique key:

```csharp
QuerySpecification<Customer> query = Spec.Query<Customer>()
    .OrderBy(c => c.Name)
    .ThenBy(c => c.Id)
    .Page(pageNumber: 2, pageSize: 20);
```

## Offset paging

`Page(pageNumber, pageSize)` selects a page. Page numbers start at 1. `Skip` and `Take` set the two values directly:

```csharp
QuerySpecification<Order> byNumber = Spec.Query<Order>().OrderBy(o => o.Id).Page(pageNumber: 3, pageSize: 20);
QuerySpecification<Order> byOffset = Spec.Query<Order>().OrderBy(o => o.Id).Skip(40).Take(20); // the same page
```

A page number or size below 1, or a negative `Skip` or `Take`, throws `ArgumentOutOfRangeException`. Calling `Skip` or `Take` again replaces the earlier value.

## Keyset paging

Order by one unique key, take a page, and continue after the key of its last item:

```csharp
int lastId = 2; // the Id of the last order on the previous page

QuerySpecification<Order> nextPage = Spec.Query<Order>()
    .OrderBy(o => o.Id)
    .Take(2)
    .SeekAfter(lastId);
```

On SQLite with Entity Framework Core 10, this becomes:

```sql
SELECT "o"."Id", "o"."CustomerId", "o"."PlacedAt", "o"."Status", "o"."Total"
FROM "Orders" AS "o"
WHERE "o"."Id" > @Value
ORDER BY "o"."Id"
LIMIT @p
```

- The query must be ordered by exactly one key before you call `SeekAfter`. Otherwise it throws `InvalidOperationException`.
- The key should be unique. Items that share the last key are skipped.
- The key is converted to the type of the sort key when possible. A value that cannot be converted throws `ArgumentException`.
- The position is not part of the criteria, so a total count still counts every matching item.
- Changing the ordering afterwards, with `OrderBy` or `ThenBy`, removes the position. Call `SeekAfter` last.

To walk through all pages:

```csharp
QuerySpecification<Order> first = Spec.Query<Order>().OrderBy(o => o.Id).Take(2);
PagedResult<Order> page = first.ToPagedResult(orders);

while (page.HasNextPage)
{
    int last = page.Items[^1].Id;
    page = first.Clone().SeekAfter(last).ToPagedResult(orders);
}
```

## Accepting either style

`PageRequest` is a union of `OffsetPage(Number, Size)` and `KeysetPage(After, Size)`. Use it for a method that lets the caller choose:

```csharp
public class OrderQueries(ShopContext db)
{
    public Task<PagedResult<Order>> GetOrders(PageRequest page) =>
        db.Orders.ToPagedResultAsync(Spec.Query<Order>().OrderBy(o => o.Id).Page(page));
}
```

```csharp
OrderQueries queries = new(db);

PagedResult<Order> third = await queries.GetOrders(new OffsetPage(Number: 3, Size: 50));
PagedResult<Order> next = await queries.GetOrders(new KeysetPage(After: 150, Size: 50));
```

Unions need C# 15. With an older compiler, write `new PageRequest(new OffsetPage(3, 50))`, and read the case from its `Value` property.

`KeysetPage(After: null, size)` asks for the first page, as long as the sort key cannot be null. For a key that can, see [Null sort keys](#null-sort-keys).

`Page(...)` replaces the previous position: an offset page clears a keyset position, and a keyset page clears an offset. Calling `Skip` and `SeekAfter` yourself does not clear anything, and the query then skips rows after the position. `Page(default(PageRequest))` throws `ArgumentException`.

## PagedResult

`ToPagedResult` in memory, `ToPagedResultAsync` with Entity Framework Core and `PageAsync` on a [repository](./repositories.md) return a `PagedResult<T>`. Against a database this takes two queries, one for the total and one for the page.

| Member | Meaning |
|---|---|
| `Items` | The items on this page |
| `TotalCount` | The number of matching items across all pages |
| `PageNumber` | The one-based page number |
| `PageSize` | The maximum number of items on a page |
| `TotalPages` | The number of pages needed for every matching item |
| `HasNextPage` | Whether `PageNumber` is below `TotalPages` |
| `HasPreviousPage` | Whether `PageNumber` is above 1 |
| `Map(selector)` | The same page with each item converted |

`Map` is convenient for turning entities into view models without losing the page details:

```csharp
PagedResult<Order> page = Spec.Query<Order>().OrderBy(o => o.Id).Page(1, 2).ToPagedResult(orders);
PagedResult<string> labels = page.Map(o => $"Order {o.Id}");
```

You can also create one yourself with `new PagedResult<T>(items, totalCount, pageNumber, pageSize)`. Null items throw `ArgumentNullException`.

### PagedResult and keyset pages

A keyset page has no page number of its own. Walking through five orders two at a time gives:

| Items | `PageNumber` | `HasNextPage` | `HasPreviousPage` |
|---|---|---|---|
| 1, 2 | 1 | true | false |
| 3, 4 | 1 | true | false |
| 5 | 3 | false | true |

Only `Items`, `TotalCount` and `HasNextPage` are useful here. A page that comes back short, or empty past the end, is the last one. When the number of items is an exact multiple of the page size, the last full page still reports a next page, and that page is empty.

Whether a next page exists depends on how many rows the query read, before `PostProcess` or `PostProcessResults` runs. A page can therefore hold fewer items than its size and still have a next page.

## Null sort keys

Databases disagree about where null sorts. The library makes it the same everywhere: null sorts before every other value, so ascending pages start with the null rows and descending pages end with them. On a database it does so by testing for null first:

```csharp
QuerySpecification<Customer> query = Spec.Query<Customer>()
    .OrderBy(c => c.Email) // string?
    .Take(2);
```

```sql
ORDER BY "c"."Email" IS NOT NULL, "c"."Email"
LIMIT @p
```

That extra expression can stop an index from supplying the order. If you want index-ordered scans on a nullable column, use a non-nullable key or put a non-nullable key first.

### Seeking after null

When the key can be null, null is a position like any other. `SeekAfter(null)` and `KeysetPage(After: null, size)` then mean "after the null rows", not "the first page". Start with a plain `Take(size)` and seek only for the pages after it:

```csharp
QuerySpecification<Customer> firstPage = Spec.Query<Customer>().OrderBy(c => c.Email).Take(2);

string? lastEmail = null; // the last customer on that page has no email
QuerySpecification<Customer> secondPage = firstPage.Clone().SeekAfter(lastEmail);
```

### Which keys can be null

| Sort key | Can be null |
|---|---|
| A value type, or a reference property declared non-nullable (`string Name`), read through links declared non-nullable | no |
| `int?`, `string?` | yes |
| A computed key of a reference type, such as a concatenated string | yes |
| `o.Customer!.Name` or `o.Customer!.Age`, where `Customer` is declared nullable | yes, whatever the last property is |
| A computed value that reads through such a link: `o.Customer!.Age + 1` | yes |
| `Nullable<T>.Value`, or a cast such as `(int)b.Bonus!` | yes |
| A value type that tests the link: `o.Customer != null ? o.Customer.Age : 0` | no |
| A value type with `??` whose right side does not read through such a link | no |

The library follows the nullable annotations of every property on the key's path. If the application switches `NullabilityInfoContext` off, every reference-typed key, and every value-type key read through a navigation, counts as nullable. A property that is declared non-nullable but still holds nulls is outside this contract.

## The same order in memory and in SQL

`Evaluate`, `Apply` and `ToPagedResult` over a collection, and `InMemoryRepository<T>`, order rows as the database does. A key that reads through a missing navigation is null there, instead of throwing `NullReferenceException`:

```csharp
QuerySpecification<Order> query = Spec.Query<Order>().OrderBy(o => o.Customer!.Age);
List<Order> sorted = [.. query.Evaluate(orders)]; // orders without a customer come first
```

For ordinary keys that is all you need to know. The rest of this section lists the rules for computed keys, where `b` is a book with an optional `Author`.

### Values

- A value read through a missing link is null, also in a calculation (`b.Author!.Rank + 1`) and in a method call on it (`b.Author!.Nickname!.Trim()`).
- `.Value` and a cast of a nullable value to its underlying type are null when there is no value.
- `??` applies to a value read through a missing link: `b.Author!.Bonus ?? 0` is 0. When the right side reads through the missing link too, the result is null: `b.Author!.Bonus ?? b.Author!.Rank`. A nullable value read that way falls back as `COALESCE` does.
- These give a value even through a missing link: `GetValueOrDefault()`, `GetValueOrDefault(x)`, string `+` and `string.Concat` (a missing string is empty), `ToString()` of a value type, and `FirstOrDefault()` and the other `...OrDefault` methods of a value type.

### Collections

An aggregate over the collection of a missing navigation runs over no rows, also after `Where`, `Select`, `OrderBy`, `Skip`, `Take`, `Distinct` or `AsQueryable`:

| Over no rows | Result |
|---|---|
| `Count`, `Count()`, `LongCount()`, `Sum` | 0 |
| `Any`, `Contains` | false |
| `All` | true |
| `Max`, `Min`, `Average`, `First`, `Single`, `ElementAt` | null |
| `Count` of a primitive collection (one stored as JSON) read through a missing navigation | null, as `json_array_length` of NULL is |

- A key that reads `Max`, `Min` or `Average` is nullable even without a link. A test that proves there are rows makes it non-nullable: `b.Reviews.Any() ? b.Reviews.Max(r => r.Score) : 0`.
- In a test, `Count == 0`, `Count < 1`, `!(Count > 0)`, `Sum == 0`, `All(...)` and `!Any()` are read over no rows too. A count or sum compared with a constant proves there are rows only when the comparison over no rows would give another answer.
- Nested lambdas follow the same rules, whether they read their own element's missing navigation (`b.Reviews.Sum(r => r.Reviewer!.Rank)`) or the outer row's (`b.Reviews.Count(r => r.Score > b.Author!.Rank)`). A predicate of a missing value is false (true for `All`), and aggregates skip nulls.

### Boolean keys

- A key that compares values or calls a bool method is true or false, never null: `b.Author!.Name.StartsWith("B")` is false, and `b.Author!.Bonus == null` is true.
- `HasValue` is true or false, as `IS NOT NULL` is. `Equals` compares as `==` does, so two missing values are equal.
- A bool value read through a missing link is null. `!`, `&&`, `||`, `&` and `|` then follow SQL's three-valued logic.
- Nullable `bool` and `Guid` keys can be sought. False comes before true.

### Conditional keys

- A test that is not true takes the else branch.
- A test that negates `<`, `<=`, `>` or `>=` is not true when a value is null, because Entity Framework Core sends it as `NOT (comparison)`. The spelling does not matter: `!(a > b)`, `(a > b) == false`, `false == (a > b)`, `(a > b) != true`. As a value, these spellings are also read as Entity Framework Core reads them, also on types with comparison operators such as `System.Version`. Tests nested in a test follow the same rules.
- A branch that reads through a missing link its test does not check is null: `b.Author!.Rank <= 0 ? -1 : b.Author!.Rank`.
- Some tests prove nothing about the link, so a branch that reads it makes the key nullable:
  - a negated bool value: `!b.Author!.Active ? 0 : b.Author.Rank`
  - a `??`: `(b.Author!.Bonus ?? 0) > 0 ? b.Author.Rank : 0`
  - an equality whose other side hides the link inside `??`
  - a static bool method: `string.IsNullOrEmpty(b.Author!.Name)`

## Entity Framework Core 8

Version 8 returns NULL in a few places where versions 10 and 11 return a value. The in-memory path follows 10 and later, so on version 8 these sort keys can order rows with missing values differently in the database and in memory:

- `Any()` of a primitive collection. Memory gives `false`.
- `<`, `<=`, `>` and `>=` with a null value, used as a bool key, in a test, under `!`, `&&`, `&` or `|`, or inside a nested lambda. Examples: `b.Bonus > 3`, `!(b.Author!.Rank > 5) ? 1 : 2` and `b.Reviews.All(r => r.Reviewer!.Rank > 3)`. Memory reads the comparison as false.
- `&`, `|` and `ToString()` of a value read through a missing navigation. Memory gives the value.

For example, `OrderBy(o => o.Customer!.Age > 20)` followed by `ThenBy(o => o.Id)` sends the bare comparison on version 8, so an order without a customer sorts first, as NULL:

```sql
ORDER BY "c"."Age" > 20, "o"."Id"
```

Version 10 sends a `CASE`, and that order sorts with the false ones:

```sql
ORDER BY CASE
    WHEN "c"."Age" > 20 THEN 1
    ELSE 0
END, "o"."Id"
```

## Edge cases and limits

- **`SelectMany`.** Offset paging counts the flattened results. Running a specification that has both `SelectMany` and a keyset position throws `InvalidOperationException`.
- **No page size.** Without `Take`, the items returned count as one page, so `TotalPages` is of little use after a `Skip` alone. After `Take(0)`, `TotalPages` is 0.
- **Projected specifications in memory.** `ToPagedResult(list)` on a `QuerySpecification<T, TResult>` returns a `PagedResult<T>` of the unprojected items. Pass `list.AsQueryable()` to get a `PagedResult<TResult>`.
- **`Guid` keys.** The database orders a `Guid` by its own representation, which is text on SQLite. Memory uses `Guid.CompareTo`, so the two orders can differ.
- **Text keys.** The database compares text by its own collation, and memory compares it by the current culture, so upper and lower case can sort differently.

## See also

- [Query specifications](./query-specifications.md)
- [Repositories](./repositories.md): `PageAsync`
- [Entity Framework Core](./entity-framework-core.md): `ToPagedResultAsync`
