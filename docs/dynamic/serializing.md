---
title: "Serializing specifications"
description: "Write a specification as filter text or JSON so it can be stored or sent to another service, and rebuild it there."
---

A specification written in code is a delegate and an expression tree, which you cannot put in a database column or a message. If its conditions are simple enough, you can convert it to text or JSON, store that, and rebuild the specification later or in another service.

```csharp
using Masterly.Specification;

string[] cities = ["Amman", "Irbid"];

ISpecification<Customer> coded = Spec.Where<Customer>(c =>
    c.Age >= 18 && (cities.Contains(c.Address!.City) || c.Name.StartsWith("A")) && !(c.Balance < 1000));

string filterText = coded.ToFilterString();
Console.WriteLine(filterText);

string filterJson = coded.ToJson();
ISpecification<Customer> restored = Spec.FromJson<Customer>(filterJson);
```

```text
Age >= 18 and (Address.City in ('Amman', 'Irbid') or Name startswith 'A') and not (Balance < 1000)
```

| Method | Returns |
|--------|---------|
| `ToFilterString()` | a [text filter](text-filters.md), for `Spec.Parse<T>` |
| `ToJson(indented)` | [JSON rules](json-rules.md), for `Spec.FromJson<T>`. Compact unless `indented` is `true` |
| `ToFilterRule()` | the `FilterRule` model behind both |
| `TryToFilterRule(out rule)` | `false` instead of an exception when the specification cannot be converted |

The methods work on any `ISpecification<T>`, including combined ones. The current values of captured variables are written, not their names.

## What can be converted

Conditions joined with `&&`, `||` and `!`, where each condition is one of these:

| Condition | Example | Written as |
|-----------|---------|------------|
| A member compared with a value | `c.Balance > min` | `Balance > 15` |
| The value on the left | `18 <= c.Age` | `Age >= 18` |
| A null check | `c.Email == null`, `c.Score.HasValue` | `Email is null`, `Score is not null` |
| A text test | `c.Name.StartsWith("A")` | `Name startswith 'A'` |
| Membership in a list | `cities.Contains(c.City)` | `City in ('Amman', 'Irbid')` |
| A collection member containing a value | `c.Tags.Contains("vip")` | `Tags contains 'vip'` |
| A boolean member | `c.IsActive`, `!c.IsBanned` | `IsActive == true`, `IsBanned != true` |
| An enum | `c.Status == CustomerStatus.Active` | `Status == 'Active'` |

Members can be nested, such as `c.Address.City` or `c.CreatedAt.Year`.

## What cannot

Anything else throws `NotSupportedException` with the condition that was the problem:

```csharp
ISpecification<Customer> bigSpender = Spec.Where<Customer>(c => c.Orders.Any(o => o.Total > 1000));

if (!bigSpender.TryToFilterRule(out FilterRule? saved))
    Console.WriteLine("This rule cannot be saved.");

try
{
    bigSpender.ToFilterRule();
}
catch (NotSupportedException exception)
{
    Console.WriteLine(exception.Message);
}
```

```text
This rule cannot be saved.
'Orders.Any(o => o.Total > 1000)' cannot be expressed as a filter rule. Supported conditions compare a member with a value, test it for null, test a string with Contains/StartsWith/EndsWith, or test membership in a list.
```

Common cases:

- Other method calls: `ToLower()`, `string.IsNullOrEmpty`, `Any(...)` on a collection, a `StringComparison` argument.
- Arithmetic (`c.Age + 1 > 18`) and comparisons between two members.
- `Exactly`, `AtLeast`, `AtMost` and conditional expressions, because they count or branch.
- Conditions that read the clock: `InThePast()`, `Today()`, `Within(...)`, `DateTime.Now`. A filter holds fixed values and would stop following the time.
- Casts that can change a value: `(int)p.Price == 5`, or a `float` member compared with a `double` it cannot hold exactly. A stored rule could not keep their meaning.
- A very large `Xor` or `Iff`, with more than 256 expression nodes on a side. Small ones are written out with `and`, `or` and negations.

Casts that keep every value are fine: comparing a nullable with its type, an enum with its underlying type, or a small number type with a larger one (`byte` or `int` with `long`). A cast of a captured variable or constant, such as `c.Balance > (decimal)limit`, is calculated first and the result is written. If that conversion fails, for example `NaN` to `decimal`, the condition is not supported.

### Collections for `in`

`values.Contains(c.Member)` becomes an `in` list only when the collection is known to use default equality:

| Converted | Refused |
|-----------|---------|
| arrays, `List<T>`, `ReadOnlyCollection<T>` | a set with its own comparer, even `StringComparer.Ordinal` |
| `ImmutableArray<T>`, `ImmutableList<T>` | `ImmutableHashSet<T>`, `ImmutableSortedSet<T>` |
| `HashSet<T>`, `SortedSet<T>`, `FrozenSet<T>` with the default comparer | dictionary `Keys`, a lazy `IEnumerable<T>` |

To convert one of the refused kinds, copy it into an array or a `List<T>` first.

## How some conditions are written

- `c.Score.Value > 5` on a nullable is written without `Value`: `Score > 5`. A member *of* the value keeps the segment: `Start.Value.Year == 2024`.
- A null check directly before a test on the same text is dropped, because the filter adds it back: `c.Email != null && c.Email.Contains("@")` becomes `Email contains '@'`.
- A negated `==` on a nested path is written as `not (Address.City == 'Amman')`, not as `!=`. With `NullSafeNavigation`, the first matches when `Address` is null and the second does not. On a single member, a negated `==` is written as `!=`.
- Negated order comparisons stay negated: `not (Balance < 1000)`. They are not turned into `>=`, which differs for null.

## Edge cases and limits

- Names, messages and codes from `Named`, `WithMessage` and `WithCode` are not written. Store them next to the filter.
- The filter refers to members by name. Renaming a property breaks stored filters, so treat those names as part of your data format.
- Conversion reads members that a filter cannot: a property without a public getter, for example, is written but rejected when the text is parsed. Test the round trip for rules you store.
- Very deep nesting can be written but not read. Text is limited to 64 levels of parentheses. JSON is limited to 128 levels, and `ToJson()` throws `JsonException` beyond that. Long flat lists of conditions are no problem.
- A null specification throws `ArgumentNullException`.

## See also

- [Text filters](text-filters.md) and [JSON rules](json-rules.md): reading the result back.
- [Describing](../explaining/describing.md): text for people rather than for parsing.
- [Simplifying and comparing](../explaining/simplifying-and-comparing.md): check that a rebuilt specification is equivalent.
