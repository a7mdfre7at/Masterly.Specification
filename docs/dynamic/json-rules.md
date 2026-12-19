---
title: "JSON rules"
description: "Build specifications from JSON rule trees, the format most query-builder components produce, and work with the FilterRule model in code."
---

Query-builder components in web front ends usually produce a tree of rules as JSON. `Spec.FromJson<T>` turns such a tree into a specification. It supports the same conditions as [text filters](text-filters.md), and both are read into one model, `FilterRule`.

```csharp
using Masterly.Specification;

ISpecification<Customer> segment = Spec.FromJson<Customer>("""
    {
      "logic": "and",
      "rules": [
        { "field": "Age", "operator": ">=", "value": 18 },
        {
          "logic": "or",
          "rules": [
            { "field": "Address.City", "operator": "in", "value": ["Amman", "Irbid"] },
            { "field": "Name", "operator": "startswith", "value": "D" }
          ]
        }
      ]
    }
    """);

List<Customer> matches = dbContext.Customers.Where(segment).ToList();
```

## The format

A rule is either a **condition** or a **group**.

| Property | Used by | Meaning |
|----------|---------|---------|
| `field` | condition | The member to test, such as `Age` or `Address.City` |
| `operator` | condition | One of the operators below. Equality when left out |
| `value` | condition | Text, a number, a boolean, `null`, or an array for `in` and `between` |
| `rules` | group | The nested rules |
| `logic` | group | `and` (the default), `or`, `&&` or `\|\|` |
| `not` | both | `true` negates the rule or the whole group |

- Property names and operators are not case-sensitive. Unknown properties are ignored.
- A rule with both `field` and `rules` is rejected, and so is one with neither.
- An empty `and` group matches everything. An empty `or` group matches nothing.

### Operators

| Operator | Also accepted | Negated form |
|----------|---------------|--------------|
| `eq` | `==`, `=`, `equals`, `equal` | `ne` |
| `ne` | `!=`, `<>`, `neq`, `notequals`, `notequal` | `eq` |
| `gt` | `>`, `greaterthan` | |
| `ge` | `>=`, `gte`, `greaterthanorequal` | |
| `lt` | `<`, `lessthan` | |
| `le` | `<=`, `lte`, `lessthanorequal` | |
| `contains` | | `notcontains`, `doesnotcontain` |
| `startswith` | `beginswith` | `notstartswith` |
| `endswith` | | `notendswith` |
| `in` | | `notin`, `nin` |
| `between` | | `notbetween` |
| `isnull` | `null` | `isnotnull`, `notnull` |

Where there is no negated form, use `"not": true`. `isnull` and `isnotnull` ignore `value`.

Each operator means the same as in a text filter, including the conversion of values and the treatment of nulls. See [Text filters](text-filters.md).

## Reading rules from a request

`FilterRule` is a plain class with settable properties, so it can be the body of a request:

```csharp
app.MapPost("/customers/search", async (FilterRule rule, AppDbContext dbContext) =>
{
    SpecificationParseOptions options = new() { AllowedFields = ["Name", "Age", "Status"] };

    ISpecification<Customer> specification;
    try
    {
        specification = rule.ToSpecification<Customer>(options);
    }
    catch (SpecificationParseException exception)
    {
        return Results.BadRequest(exception.Message);
    }

    return Results.Ok(await dbContext.Customers.Where(specification).Take(100).ToListAsync());
});
```

Rules from a browser are untrusted input. Set `AllowedFields`, and limit the size of the result. The options are the same as for [text filters](text-filters.md).

## Working with FilterRule

```csharp
FilterRule rule = FilterRule.Parse("Age >= 18 and Name startswith 'A'");

string json = rule.ToJson();
string text = FilterRule.FromJson(json).ToString();
ISpecification<Customer> fromRule = rule.ToSpecification<Customer>();

Console.WriteLine(json);
Console.WriteLine(text);
```

```text
{"logic":"and","rules":[{"field":"Age","operator":"ge","value":18},{"field":"Name","operator":"startswith","value":"A"}]}
Age >= 18 and Name startswith 'A'
```

You can also build rules in code:

```csharp
FilterRule built = FilterRule.And(
    FilterRule.Condition("Age", "between", new[] { 18, 65 }),
    FilterRule.Or(
        FilterRule.Condition("Status", "eq", "Active"),
        FilterRule.Condition("Email", "isnull").Negate()));

Console.WriteLine(built);
```

```text
Age between 18 and 65 and (Status == 'Active' or Email is not null)
```

| Member | What it does |
|--------|--------------|
| `FilterRule.Condition(field, operator, value)` | Creates a condition. A null operator means equality. `value` is optional |
| `FilterRule.And(rules)`, `FilterRule.Or(rules)` | Creates a group |
| `rule.Negate()` | Returns a copy with `Not` flipped |
| `FilterRule.Parse(text)` | Reads a text filter |
| `FilterRule.FromJson(json)` | Reads JSON |
| `rule.ToJson(indented)` | Writes JSON, compact unless `indented` is `true` |
| `rule.ToString()` | Writes a text filter that parses back to an equivalent rule |
| `rule.ToSpecification<T>(options)` | Builds the specification |
| `Field`, `Operator`, `Value`, `Logic`, `Rules`, `Not` | The properties of the JSON format |
| `IsGroup` | `true` when `Rules` is not null |

`Parse` and `FromJson` check the syntax only. Field names, operators in JSON, and values are checked by `ToSpecification<T>`, because only then is the type known. `Spec.Parse<T>` and `Spec.FromJson<T>` do both steps.

## Errors

Every problem is reported as `SpecificationParseException`:

| Message | Cause |
|---------|-------|
| `The filter JSON is empty.` | null or blank text |
| `The filter JSON is malformed: ...` | not valid JSON, not an object, or nested too deeply |
| `A filter rule needs either a field or nested rules.` | `{}` or a rule with a blank field |
| `The rule for 'Age' has both a field and nested rules.` | `field` and `rules` in one rule |
| `A filter group contains a null rule.` | `null` inside `rules` |
| `Unknown operator 'like' on field 'Age'.` | not in the table above |
| `Unknown logic 'xor'. Use 'and' or 'or'.` | another value in `logic` |
| `'between' on field 'Age' needs exactly two values.` | one bound, or no array |
| `'in' on field 'Age' needs a list of values.` | a single value instead of an array |
| `Field 'Age' was given a list where a single value is expected.` | an array for a comparison |
| `A filter value must be a string, number, boolean, null or an array of those.` | an object as the value |

Unknown fields and values of the wrong type give the same messages as in text filters.

There is no `TryParse` for JSON. Catch the exception, as in the request example.

## Edge cases and limits

- A comparison without `value` compares with null. `{ "field": "Email" }` means "Email is null". `{ "field": "Score", "operator": "gt" }` matches nothing, and its negation matches everything.
- JSON may be nested at most 128 levels deep. Each group uses two levels: the object and its `rules` array. ASP.NET Core applies its own, lower limit to a request body.
- The number of rules is not limited. Limit the request size when the rules come from users.
- `Negate()` copies the rule but shares its `Rules` list with the original.
- A `double` or `float` that you pass to `FilterRule.Condition` for a `decimal` member means the number as written: `0.1` is `0.1m`. Infinity and `NaN` are rejected.
- `ToJson()` escapes characters such as `'` and `>` as `\u0027` and `\u003E`. They are read back as the same text.

## See also

- [Text filters](text-filters.md): operators, value types, nulls, options and security in detail.
- [Serializing specifications](serializing.md): create rules from specifications written in code.
- [Examples](../guides/examples.md): customer segments stored as JSON.
