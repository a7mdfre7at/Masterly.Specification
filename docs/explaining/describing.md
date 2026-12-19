---
title: "Describing and visualizing"
description: "Turn a specification into one readable line, an indented tree, a Mermaid diagram or a structure your own tools can read."
---

Rules end up in logs, admin screens and documentation. These methods turn a specification into text or a diagram, so the description always matches the code.

```csharp
using Masterly.Specification;

ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18).Named("Adult");
ISpecification<Customer> premium = Spec.Where<Customer>(c => c.Balance >= 100000).Named("Premium");
ISpecification<Customer> local = Spec.Where<Customer>(c => c.City == "Amman");

ISpecification<Customer> spec = adult.And(premium.Or(local));

Console.WriteLine(spec.Describe()); // Adult AND (Premium OR City == "Amman")
Console.WriteLine(spec.ToTreeString());

public enum Status { New, Active, Closed }

public class Customer
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public string City { get; set; } = "";
    public Status Status { get; set; }
}
```

```text
AND
|-- Adult: Age >= 18
`-- OR
    |-- Premium: Balance >= 100000
    `-- City == "Amman"
```

Specification classes are shown by their type name, so they need no `Named`:

```csharp
using System.Linq.Expressions;

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class CustomerInCity(string city) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.City == city;
}
```

```csharp
ISpecification<Customer> classes = new AdultCustomer() & !new CustomerInCity("Amman");

Console.WriteLine(classes.Describe()); // AdultCustomer AND NOT CustomerInCity
```

| Method | Returns |
|---|---|
| `Describe()` | One line. Names replace the conditions they stand for |
| `ToTreeString()` | An indented tree with names and conditions |
| `ToMermaid()` | A Mermaid flowchart |
| `ToTree()` | The structure as `SpecificationNode` objects |

None of them needs an object to test, and none of them runs a query.

`Describe()` uses the names of the parts, not the name of the specification you call it on: `adult.Describe()` gives `Age >= 18`.

## How conditions are written

Conditions read like C#, without the lambda parameter:

```csharp
int minAge = 21;
string[] cities = ["Amman", "Irbid"];

Console.WriteLine(Spec.Where<Customer>(c => c.Age >= minAge && cities.Contains(c.City)).Describe()); // Age >= 21 AND ["Amman", "Irbid"].Contains(City)
Console.WriteLine(Spec.Where<Customer>(c => c.Status == Status.Active && !c.Name.StartsWith("Test")).Describe()); // Status == Status.Active AND NOT Name.StartsWith("Test")
```

| In the specification | In the text |
|---|---|
| A captured variable | Its current value: `Age >= 21` |
| An enum constant | Its name: `Status == Status.Active` |
| Text and characters | In quotes: `"Amman"`, `'B'` |
| A date at midnight, any other date | `2025-06-01`, `2025-06-01T18:30:00` |
| A collection | `[1, 2, 3]`, cut off with `...` after ten elements |
| A captured `IQueryable`, such as a `DbSet` | Its element type, `IQueryable<Customer>`. It is never enumerated |
| `DateTime.UtcNow` in a lambda | `DateTime.UtcNow` |
| "Now" in a [date and time](../conditions/dates-and-times.md) condition | The current time as a fixed value |

Text that describes a relative date is therefore a snapshot of the moment you asked for it. Give such a specification a name if you store or compare the text.

Operators other than `And`, `Or` and `Not` have their own words:

```csharp
ISpecification<Customer> twoOfThree = Specifications.AtLeast(2, adult, premium, local);

Console.WriteLine(twoOfThree.Describe()); // AT LEAST 2 OF (Adult, Premium, City == "Amman")
Console.WriteLine(adult.Implies(premium).Describe()); // Adult IMPLIES Premium
Console.WriteLine(Spec.Where<Customer>(c => c.Age > 65 ? c.Balance > 0 : c.Balance > 500).Describe()); // IF Age > 65 THEN Balance > 0 ELSE Balance > 500
```

## Diagrams

`ToMermaid()` writes a [Mermaid](https://mermaid.js.org) flowchart. GitHub and most documentation tools render it when you put it in a `mermaid` code block.

```csharp
Console.WriteLine(spec.ToMermaid());
```

```mermaid
flowchart TD
    n0{{"AND"}}
    n1["Adult: Age #gt;= 18"]
    n0 --> n1
    n2{{"OR"}}
    n3["Premium: Balance #gt;= 100000"]
    n2 --> n3
    n4["City == #quot;Amman#quot;"]
    n2 --> n4
    n0 --> n2
```

A [trace](tracing.md) has a `ToMermaid()` of its own. It adds the values that were read, and colours satisfied nodes green and failed nodes red:

```csharp
Customer sara = new() { Name = "Sara", Age = 16, Balance = 5000, City = "Amman" };

Console.WriteLine(spec.Trace(sara).ToMermaid());
```

```mermaid
flowchart TD
    n0{{"AND"}}
    n1["Adult: Age #gt;= 18 | Age = 16"]
    n0 --> n1
    n2{{"OR"}}
    n3["Premium: Balance #gt;= 100000 | Balance = 5000"]
    n2 --> n3
    n4["City == #quot;Amman#quot; | City = #quot;Amman#quot;"]
    n2 --> n4
    n0 --> n2
    classDef pass fill:#d4edda,stroke:#28a745,color:#155724
    classDef fail fill:#f8d7da,stroke:#dc3545,color:#721c24
    class n2,n4 pass
    class n0,n1,n3 fail
```

Operators are drawn as hexagons and conditions as boxes. Quotes and angle brackets in the text are written as Mermaid entity codes.

## Work with the structure

`ToTree()` returns the root `SpecificationNode`. Use it to build your own output, such as a rule screen or a check that every condition has a name.

```csharp
foreach (SpecificationNode node in spec.ToTree().DescendantsAndSelf())
    Console.WriteLine($"{node.Kind,-9} {node.Name ?? "-",-8} {node.Description}");
```

```text
And       -        AND
Condition Adult    Age >= 18
Or        -        OR
Condition Premium  Balance >= 100000
Condition -        City == "Amman"
```

| Member | Meaning |
|---|---|
| `Kind` | The role of the node, a `SpecificationNodeKind` |
| `Name`, `Message`, `Code` | The metadata attached with `Named`, `WithMessage` and `WithCode`, or the class name. `null` when there is none |
| `Description` | The condition text for a leaf, the operator for anything else |
| `Label` | The name followed by the description. Also returned by `ToString()` |
| `Condition` | The lambda of a condition node. `null` for operators |
| `Count` | The required number for `Exactly`, `AtLeast` and `AtMost` |
| `Children` | The child nodes |
| `IsLeaf` | `true` for a condition |
| `DescendantsAndSelf()` | This node and everything below it, parents first, left to right |
| `Leaves()` | The conditions below this node |

### Node kinds

| `SpecificationNodeKind` | Satisfied when |
|---|---|
| `Condition` | The single condition holds |
| `And` | Every child is satisfied |
| `Or` | At least one child is satisfied |
| `Not` | The child is not satisfied |
| `Xor` | Exactly one of the two children is satisfied |
| `Implies` | The first child is not satisfied, or the second is |
| `Iff` | Both children have the same outcome |
| `Nand` | The two children are not both satisfied |
| `Nor` | Neither child is satisfied |
| `AndNot` | The first child is satisfied and the second is not |
| `Exactly`, `AtLeast`, `AtMost` | `Count` children are satisfied, or at least or at most that many |
| `Conditional` | The first child picks which of the other two decides |
| `Group` | The single child is satisfied. A name around something that already has one |

### Where the structure comes from

- Specifications combined with the library's operators keep their parts and the parts' names.
- Anything else, such as one long lambda or a class of your own, is split at `&&`, `||`, `!` and `? :`.
- Nested `And` (or `Or`) nodes without a name are merged into one. `a.And(b).And(c)` is one `AND` with three children.
- A condition joined with the non-short-circuit `&`, `|` or `^` is not split.

## Edge cases and limits

- Methods that rebuild the expression lose the names inside: `Simplify()`, `AsOf`, `Shifted`, `OnlyWhen` and `SkipWhen` with a delegate, and cross-type methods such as `On`. Name the result.
- A condition given as a compiled delegate cannot be read. `new ConditionalSpecification<T>(predicate, ...)` shows its test as `<predicate>(x)`.
- Captured objects are read while the text is written, so their property getters run. A getter that throws is left in the text as written.
- Specifications of any depth and length can be described. A very deep one is processed on a dedicated thread while the caller waits, so a `ToExpression()` override of yours may run on that thread.
- A null specification throws `ArgumentNullException`.

## See also

- [Named specifications](named.md)
- [Tracing](tracing.md)
- [Serializing](../dynamic/serializing.md): text and JSON that can be read back into a specification. `Describe()` is for people only.
