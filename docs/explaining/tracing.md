---
title: "Tracing"
description: "Find out why an object passed or failed a specification, condition by condition, with the values that were read."
---

`IsSatisfiedBy` answers yes or no. `Trace` answers why: it evaluates every part of a specification against one object and records each outcome together with the values it read.

```csharp
using Masterly.Specification;

ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18).Named("Adult");
ISpecification<Customer> premium = Spec.Where<Customer>(c => c.Balance >= 100000).Named("Premium");
ISpecification<Customer> local = Spec.Where<Customer>(c => c.City == "Amman");

ISpecification<Customer> spec = adult.And(premium.Or(local));
Customer sara = new() { Name = "Sara", Age = 16, Balance = 5000, City = "Zarqa" };

SpecificationTrace trace = spec.Trace(sara);
Console.WriteLine(trace);

public class Customer
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public string City { get; set; } = "";
    public string? Email { get; set; }
}
```

```text
[FAIL] AND
|-- [FAIL] Adult: Age >= 18  (Age = 16)
`-- [FAIL] OR
    |-- [FAIL] Premium: Balance >= 100000  (Balance = 5000)
    `-- [FAIL] City == "Amman"  (City = "Zarqa")
```

Specification classes need no `Named`. The trace shows their type names:

```csharp
using System.Linq.Expressions;

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class PremiumCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= 100000;
}

public class CustomerInCity(string city) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.City == city;
}
```

```csharp
ISpecification<Customer> classes = new AdultCustomer() & (new PremiumCustomer() | new CustomerInCity("Amman"));

Console.WriteLine(classes.Trace(sara));
```

```text
[FAIL] AND
|-- [FAIL] AdultCustomer: Age >= 18  (Age = 16)
`-- [FAIL] OR
    |-- [FAIL] PremiumCustomer: Balance >= 100000  (Balance = 5000)
    `-- [FAIL] CustomerInCity: City == "Amman"  (City = "Zarqa")
```

A trace runs in memory, on an object you already have. It is meant for explaining an outcome, so use `IsSatisfiedBy` in loops that only need yes or no.

## List the reasons

`GetFailureReasons()` returns one sentence per condition that caused the failure. It is empty when the specification is satisfied.

```csharp
foreach (string reason in trace.GetFailureReasons())
    Console.WriteLine(reason);
```

```text
Adult: Age >= 18 was not satisfied (Age = 16)
Premium: Balance >= 100000 was not satisfied (Balance = 5000)
City == "Amman" was not satisfied (City = "Zarqa")
```

When a specification has a message, the message replaces the generated sentence. The values that were read are still added:

```csharp
ISpecification<Customer> withMessage = Spec.Where<Customer>(c => c.Age >= 18)
    .WithMessage("Customer must be 18 or older");

Console.WriteLine(withMessage.Trace(sara).GetFailureReasons()[0]);
```

```text
Customer must be 18 or older (Age = 16)
```

A message on a combined specification stands for everything beneath it. The conditions inside are then not listed one by one.

Conditions that passed can also be the cause, for example under a `Not`:

```csharp
Console.WriteLine(local.Not().Trace(new Customer { City = "Amman" }).GetFailureReasons()[0]);
```

```text
City == "Amman" was satisfied but must not be (City = "Amman")
```

## Which conditions count as causes

`GetCauses()` returns the same conditions as `SpecificationTrace` objects. It works for a satisfied specification too, where it returns what made it pass. Only the responsible conditions are reported:

| Node | When satisfied | When not satisfied |
|---|---|---|
| `AND` | every child | the children that failed |
| `OR` | the children that passed | every child |
| `NAND` | the children that failed | both children |
| `NOR` | both children | the children that passed |
| `AND NOT` | both children | the first if it failed, the second if it passed |
| `IMPLIES` | the first if it failed, the second if it passed, or both when both passed | both children |
| `IF / THEN / ELSE` | the test and the branch it chose | the test and the branch it chose |
| `NOT`, `XOR`, `IFF`, `EXACTLY`, `AT LEAST`, `AT MOST` | every child | every child |

```csharp
foreach (SpecificationTrace cause in trace.GetCauses())
    Console.WriteLine($"{cause.Node.Label}: {string.Join(", ", cause.Values)}");
```

```text
Adult: Age >= 18: [Age, 16]
Premium: Balance >= 100000: [Balance, 5000]
City == "Amman": [City, Zarqa]
```

## Throw with an explanation

`EnsureSatisfiedBy` is a guard clause. It does nothing when the object passes, and throws `SpecificationNotSatisfiedException` with the reasons when it does not:

```csharp
try
{
    spec.EnsureSatisfiedBy(sara, "Cannot open the account");
}
catch (SpecificationNotSatisfiedException exception)
{
    Console.WriteLine(exception.Message);
    Console.WriteLine(exception.Reasons.Count);
}
```

```text
Cannot open the account: Adult: Age >= 18 was not satisfied (Age = 16); Premium: Balance >= 100000 was not satisfied (Balance = 5000); City == "Amman" was not satisfied (City = "Zarqa").
3
```

The second argument is optional. Without it the message starts with "The specification was not satisfied". `Reasons` holds the sentences from `GetFailureReasons()`. The trace is only computed after a failure, so the passing case costs no more than `IsSatisfiedBy`.

To check many rules and report them all with codes and severities, use a [policy](../rules/policies.md).

## Walk the trace

| Member | Meaning |
|---|---|
| `IsSatisfied` | The outcome of this node |
| `Node` | The `SpecificationNode` that was evaluated: kind, name, message, code, description |
| `Children` | The traces of the child nodes |
| `Values` | The members a condition read, keyed by path such as `Address.City`. Empty for composite nodes |
| `Error` | The exception the condition threw, if any |
| `HasErrors` | `true` when any condition in this subtree threw |
| `DescendantsAndSelf()` | This trace and everything below it, parents first |
| `GetCauses()`, `GetFailureReasons()` | See above |
| `ToString()` | The indented tree |
| `ToMermaid()` | A flowchart with satisfied nodes in green and failed nodes in red |

```csharp
IEnumerable<string> failed = trace.DescendantsAndSelf()
    .Where(t => t.Node.IsLeaf && !t.IsSatisfied)
    .Select(t => t.Node.Name ?? t.Node.Description);

Console.WriteLine(string.Join(", ", failed)); // Adult, Premium, City == "Amman"
```

See [Describing and visualizing](describing.md) for the members of `SpecificationNode` and for diagrams.

## Every condition is evaluated

A normal evaluation stops early: `a && b` does not look at `b` when `a` is false. A trace evaluates every condition, so the report is complete. That has one consequence. A condition that is normally protected by a null check can throw during a trace.

```csharp
ISpecification<Customer> corporate = Spec.Where<Customer>(
    c => c.Email != null && c.Email.EndsWith("@corp.com"));

SpecificationTrace noEmail = corporate.Trace(sara);

Console.WriteLine(noEmail);
Console.WriteLine(noEmail.HasErrors);
```

```text
[FAIL] AND
|-- [FAIL] Email != null  (Email = null)
`-- [FAIL] Email.EndsWith("@corp.com")  (Email = null)  !! NullReferenceException: Object reference not set to an instance of an object.
True
```

The exception does not escape. It is stored in `Error`, the condition counts as not satisfied, and `HasErrors` is `true`.

### How errors affect the result

- When the other children already settle a node's result, that result stands. An `OR` with another child that passes is still `PASS`, and an `AND` with another child that fails is a plain `FAIL`, as above.
- When the result depends on the condition that threw, the node is reported as `FAIL`, whatever the operator. A `NOT` over an error is not turned into a `PASS`. The node's `Error` holds the exception of the child that left it undecided.
- `GetFailureReasons()` then lists the conditions that could not be evaluated.

```csharp
ISpecification<Customer> notCorporate = Spec.Where<Customer>(c => !c.Email!.EndsWith("@corp.com"));

Console.WriteLine(notCorporate.Trace(sara).GetFailureReasons()[0]);
```

```text
Email.EndsWith("@corp.com") could not be evaluated: Object reference not set to an instance of an object.
```

`EnsureSatisfiedBy` calls `IsSatisfiedBy` first, so there an unprotected condition throws its own exception, not `SpecificationNotSatisfiedException`.

## Edge cases and limits

- A trace evaluates the specification's expression. If a class overrides `IsSatisfiedBy` with different logic, the trace does not see it.
- Only `&&`, `||`, `!` and `? :` are split into nodes. A chain joined with the non-short-circuit `&`, `|` or `^` is one condition.
- A null array or string that a condition reads with `Contains` or `SequenceEqual` counts as empty, as it does in `IsSatisfiedBy`.
- Values are shown with at most ten elements of a collection. A collection of objects is shown as a count, such as `3 item(s)`.
- A captured `IQueryable` is never enumerated, so tracing does not run a query on it.
- Tracing a [cached](../core/performance.md) specification describes the frozen expression. The names of the inner specification are kept only while it still produces the same expression.

### Threads and very deep specifications

Specifications with thousands of conditions can be traced at any depth, also on threads with small stacks and on a busy or capped thread pool.

- Every condition runs, and every member is read, on the calling thread. `Trace` is safe under a lock that the entity's getters also take, and a condition that reads `[ThreadStatic]` state sees the same value as in `IsSatisfiedBy`.
- `ToString()` and `ToMermaid()` also run entirely on the calling thread, including the `ToString()` of the traced values.
- Combining the outcomes, which runs none of your code, may continue on a dedicated large-stack thread, never on a thread-pool thread.
- Building the tree may also use that thread when the specification is very deep. A `ToExpression()` override of yours, or the getter of a captured object, can then run there.

## See also

- [Counterfactuals](counterfactuals.md): what would have to change for the object to pass.
- [Named specifications](named.md): names and messages for readable traces.
- [Diagnostics](diagnostics.md): the older, flat `Evaluate` and `Explain`.
