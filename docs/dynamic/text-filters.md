---
title: "Text filters"
description: "Turn a filter written as text, such as a query string or a saved search, into a specification that runs in memory and in the database."
---

Sometimes the condition is not known when you write the code. It comes from a search box, a query string or a row in a settings table. `Spec.Parse<T>` turns such text into an ordinary specification. You can combine it with other specifications, evaluate it in memory, or pass it to a database query.

```csharp
using Masterly.Specification;

ISpecification<Customer> spec = Spec.Parse<Customer>(
    "Age >= 18 and (Address.City in ('Amman', 'Irbid') or Name startswith 'D')");

List<Customer> customers = dbContext.Customers.Where(spec).ToList();
```

The query it sends to SQLite through Entity Framework Core:

```sql
WHERE "c"."Age" >= @p AND ("a"."City" IN ('Amman', 'Irbid') OR "c"."Name" LIKE @p1_startswith ESCAPE '\')
```

Values become query parameters. No part of the text is executed as code or copied into the SQL as syntax.

## Syntax

### Operators

| Operator | Meaning | Example |
|----------|---------|---------|
| `==`, `=`, `eq` | equal | `Name == 'Ali'` |
| `!=`, `<>`, `ne` | not equal | `Status != Active` |
| `>`, `gt` | greater than | `Age > 18` |
| `>=`, `ge` | greater than or equal | `Age >= 18` |
| `<`, `lt` | less than | `Balance < 100.5` |
| `<=`, `le` | less than or equal | `CreatedAt <= '2024-12-31'` |
| `contains` | text contains a substring, or a collection contains a value | `Name contains 'a'`, `Tags contains 'vip'` |
| `startswith` | text starts with | `Name startswith 'A'` |
| `endswith` | text ends with | `Email endswith '.com'` |
| `in (...)` | equal to one of the values | `Age in (18, 21)` |
| `between ... and ...` | within a range, both ends included | `Age between 18 and 65` |
| `is null`, `is not null` | null test | `Email is null` |
| the field alone | a boolean field is true | `IsActive` |

Put `not` in front of `in`, `between`, `contains`, `startswith` and `endswith` to negate them: `Status not in (Pending, Suspended)`. To negate any other comparison, use parentheses: `not (Age > 18)`.

### Logic

| Form | Example |
|------|---------|
| `and`, `&&` | `Age >= 18 and IsActive` |
| `or`, `\|\|` | `IsPremium or Balance > 1000` |
| `not`, `!` | `not IsActive` |
| `( ... )` | `(IsPremium or IsActive) and Age >= 18` |
| `true`, `false` | matches everything, or nothing |

`not` binds tightest, then `and`, then `or`. So `a or b and c` means `a or (b and c)`.

### Fields

- A field is a public property or field of `T`. Only members with a public getter can be read. A property with a private or internal getter is an unknown field, even when its setter or `init` accessor is public.
- Use dots for nested members: `Address.City`. Members of framework types work too: `Name.Length > 4`, `CreatedAt.Year == 2024`. A path can have at most 32 segments.
- Names and keywords are not case-sensitive. If two members differ only in case, write the exact name.
- The words `not`, `true` and `false` cannot start a condition as a field name. Use [JSON rules](json-rules.md) for members with those names.

### Values

| Written as | Read as |
|------------|---------|
| `18`, `-3`, `99.95` | a number |
| `'Amman'` or `"Amman"` | text |
| `true`, `false`, `null` | the literal |
| any other bare word, such as `Active` | text, which is convenient for enum members |

To write a quote inside text, double it (`'O''Brien'`), escape it with a backslash (`'O\'Brien'`), or use the other kind of quote (`"O'Brien"`). Write a backslash before a quote or before another backslash as `\\`.

### Grammar

```text
filter    := or
or        := and ( ("or" | "||") and )*
and       := unary ( ("and" | "&&") unary )*
unary     := ("not" | "!") unary | primary
primary   := "(" filter ")" | "true" | "false" | condition
condition := field comparison value
           | field ["not"] ("contains" | "startswith" | "endswith") value
           | field ["not"] "in" "(" [ value ("," value)* ] ")"
           | field ["not"] "between" value "and" value
           | field "is" ["not"] "null"
           | field
```

## Value types

Each value is converted to the type of its field:

| Field type | Write the value as |
|------------|--------------------|
| whole numbers | `18`, or quoted `'18'` |
| `decimal`, `double`, `float` | `99.95`, or quoted `'99.95'` |
| `bool` | `true` or `false` |
| `string`, `char` | `'text'` |
| an enum | a member name (`Active`, any case) or its number |
| `Guid` | `'6f9619ff-8b86-d011-b42d-00c04fc964ff'` |
| `DateTime`, `DateTimeOffset`, `DateOnly` | `'2024-01-01'`, `'2024-01-01T08:00:00'` |
| `TimeOnly`, `TimeSpan` | `'08:30'`, `'01:30:00'` |

Nullable versions of these types work the same way. Dates and numbers are read with the invariant culture. A `DateTimeOffset` without an offset is taken as UTC.

A value is never silently changed into another one. When the conversion would lose something, the filter is rejected:

- `Age == 1.5` is refused for a whole-number field, and so is `Status == 1.5` for an enum or a number that does not fit its underlying type.
- `Balance == '1,5'` and `'1,000'` are refused. Numbers have no thousands separator and use a point for decimals.
- An unquoted number with leading zeros is refused. Quote zip codes, phone numbers and similar codes: `Zip == '01234'`. `0`, `0.5` and `-0.25` are fine. A numeric field accepts the quoted form, so `Age == '007'` means 7.

## Nulls

| Condition | For a null field |
|-----------|------------------|
| `contains`, `startswith`, `endswith` on text or a collection | no match |
| `>`, `>=`, `<`, `<=`, `between` | no match |
| the negation of those, such as `not (Score > 5)` or `Score not between 1 and 5` | **match** |
| `Email != 'x'` | match |
| `Email is null`, `Email == null` | match |

These answers are the same in memory and in SQL, on every provider and every supported version of Entity Framework Core.

- To include nulls in a range, add them: `Score > 5 or Score is null`. To leave them out of a negation, write `not (Score > 5) and Score is not null`.
- Comparing the order with null itself (`Score > null`, `Email between null and 'm'`) matches nothing, so its negation matches everything. For a field that cannot be null, it is an error.

A null *in the middle of a path* is different. `Address.City == 'Amman'` throws `NullReferenceException` in memory when `Address` is null. Set `NullSafeNavigation` to avoid that. Databases handle it by themselves.

## Handling errors

A filter that cannot be read, or does not fit the type, throws `SpecificationParseException` (a `FormatException`). `Spec.TryParse` returns `false` and the message instead:

```csharp
string[] inputs = ["Age >= 18 and", "Age >= 'old'", "Agee > 5", "Zip == 01234"];

foreach (string input in inputs)
{
    if (!Spec.TryParse(input, out ISpecification<Customer>? parsed, out string? error))
        Console.WriteLine(error);
}
```

```text
Expected a field name but found 'end of filter' (at position 13)
Cannot use value "old" for field 'Age' of type Int32.
Unknown field 'Agee': type Customer has no public member 'Agee'.
'01234' has leading zeros; quote it to compare it as text (at position 7)
```

`Position` is the zero-based character where reading failed. It is null when the text is well formed but does not fit the type, as with an unknown field.

```csharp
try
{
    Spec.Parse<Customer>("Age >= 18 or (IsActive");
}
catch (SpecificationParseException exception)
{
    Console.WriteLine(exception.Position);
    Console.WriteLine(exception.Message);
}
```

```text
22
Expected ')' but found 'end of filter' (at position 22)
```

An empty or null filter is an error too ("The filter is empty."). If an empty search box should mean "no filter", check for that first or use `Spec.Any<T>()`.

## Options

Pass a `SpecificationParseOptions` to `Parse`, `TryParse`, `FromJson` or `FilterRule.ToSpecification`.

| Option | Default | Effect |
|--------|---------|--------|
| `AllowedFields` | `null` (every public member) | The paths a filter may use. Anything else is rejected. Not case-sensitive. |
| `IgnoreCase` | `false` | Ignores case in `==`, `!=`, `in`, `contains`, `startswith` and `endswith` on text, by lower-casing both sides. It does not affect `<` and `>`, or values inside a collection. |
| `NullSafeNavigation` | `false` | Treats a condition on `Address.City` as false, not as an error, when `Address` is null. Use it for in-memory evaluation. |
| `ParameterizeValues` | `true` | Sends values as query parameters. With `false` they are written into the SQL as literals. Lists for `in` are constants either way. |

```csharp
SpecificationParseOptions options = new()
{
    AllowedFields = ["Name", "Age", "Address.City"],
    IgnoreCase = true,
    NullSafeNavigation = true
};

ISpecification<Customer> safe = Spec.Parse<Customer>(userInput, options);
```

Without `IgnoreCase`, text comparison in a database follows the column's collation, which may ignore case by itself.

## Filters from users

A filter can only read public members and compare them with values. It cannot call methods, run code or inject SQL. Reading is still a risk, though: whoever can filter on a member can find out its value by trying, even when you never return that member.

When the text comes from someone you do not trust:

- **Set `AllowedFields`.** List each full path. `"Address"` does not allow `Address.City`. A filter on another member is refused with a message such as `Field 'Balance' is not allowed in filters.`
- **Add your own restrictions outside the filter.** Combine specifications, as below. Do not join pieces of text, because `or` in the user's part could undo yours.
- **Limit the length of the text and the size of the page.** Nesting is limited to 64 levels and paths to 32 segments, but the number of conditions is not limited. A slow filter, such as `contains` on a large unindexed column, is also still allowed.

```csharp
ISpecification<Customer> visible = Spec.Where<Customer>(c => c.IsActive && !c.IsBanned);
ISpecification<Customer> filter = visible.And(Spec.Parse<Customer>("Age >= 18"));
```

## Edge cases and limits

- `in ()` is valid and matches nothing.
- `is null` on a field that cannot be null matches nothing. `== null` on such a field is an error.
- `<` and `>` work on numbers, dates, text and enums. Enums compare by their numeric value. Types without an order, such as `bool`, are rejected.
- An enum accepts any whole number that fits its underlying type, even when no member has that value.
- A number is read as `decimal` when a `decimal` holds it exactly, and as `double` otherwise, for example for values below `1E-28`.
- Exponents (`1e3`) and a leading `+` are not part of the syntax. For a `double` or `float` field you can quote the value: `Score == '1e3'`.
- On a member typed `object`, `==` and `!=` compare numbers by value, so `Payload == 5` matches a boxed `int`, `long` or `decimal` 5. If either side is a `double` or `float`, both are compared as `double`. Other values use `object.Equals`. `in` uses plain equality, so there the boxed type matters. A database provider may not translate any of these.
- Four or more conditions joined by the same `and` or `or` are combined as a balanced tree, not as a chain. The meaning is the same, but the formatted expression groups them differently.

## See also

- [JSON rules](json-rules.md): the same filters as JSON, and the `FilterRule` model.
- [Serializing specifications](serializing.md): write a specification back to text.
- [Troubleshooting](../guides/troubleshooting.md): other error messages.
