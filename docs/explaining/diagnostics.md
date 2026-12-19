---
title: "Explain and Evaluate"
description: "The flat diagnostics API: Explain, Evaluate and GetDetailedResult, and when to use Trace instead."
---

`Explain`, `Evaluate` and `GetDetailedResult` are the library's original diagnostics. They give a flat list of conditions with a pass or fail mark. They remain supported, but for new code `Trace` and `Describe` are usually the better choice.

## Which one to use

| You want | Use |
|---|---|
| To know why an object failed, with names, messages and values | [`Trace`](tracing.md) |
| One readable line that describes a rule | [`Describe`](describing.md) |
| To throw with the reasons | [`EnsureSatisfiedBy`](tracing.md) |
| A flat list of the conditions that actually ran, in order | `Evaluate` |
| To keep code written for version 2 working | `Explain`, `Evaluate`, `GetDetailedResult` |

How `Evaluate` and `Trace` differ:

| | `Evaluate` | `Trace` |
|---|---|---|
| Result | flat list of conditions | tree that follows the operators |
| Names, messages and codes | not shown | shown |
| Values read from the object | not recorded | recorded per condition |
| Captured variables | shown as compiler-generated names | shown as their values |
| Enum constants | shown as numbers | shown by name |
| Conditions evaluated | stops early, like `&&` and `\|\|` | every condition |
| A condition that throws | the exception reaches you | recorded in `Error` |
| `Exactly`, `AtLeast`, `AtMost` | one opaque condition | one node per child |

Prefer `Evaluate` only when early stopping matters to you: a later condition is expensive, or it must not run when an earlier null check fails.

## Evaluate

```csharp
using Masterly.Specification;

ISpecification<Order> highValue = Spec.Where<Order>(o => o.Total > 100);
ISpecification<Order> priority = Spec.Where<Order>(o => o.IsPriority);
ISpecification<Order> spec = highValue.And(priority);

Order order = new() { Total = 150, Status = "Pending", IsPriority = false };

EvaluationResult result = spec.Evaluate(order);

Console.WriteLine(result.IsSatisfied); // false
Console.WriteLine(result.Summary); // FAILED
Console.WriteLine(string.Join(", ", result.GetPassedConditions())); // Total > 100: PASSED
Console.WriteLine(string.Join(", ", result.GetFailureReasons())); // IsPriority: FAILED

public class Order
{
    public decimal Total { get; set; }
    public string Status { get; set; } = "";
    public bool IsPriority { get; set; }
}
```

`EvaluationResult`:

| Member | Meaning |
|---|---|
| `IsSatisfied` | The overall outcome |
| `Summary` | `"PASSED"` or `"FAILED"` |
| `Details` | One `EvaluationDetail` per condition that ran, in order |
| `GetPassedConditions()` | The text of the details that passed |
| `GetFailureReasons()` | The text of the details that failed |

`EvaluationDetail`:

| Member | Meaning |
|---|---|
| `Condition` | The text of the condition |
| `Passed` | Whether it held |
| `ActualValue`, `ExpectedValue` | Values you can supply when you create a detail yourself. `Evaluate` leaves them `null` |
| `ToString()` | `condition: PASSED` or `condition: FAILED`, with `(actual: ...)` when a failed detail has an actual value |

Both classes have public constructors, so you can build results of your own in the same shape.

A condition that was not reached is not in the list. Here the first condition fails, so the second never runs:

```csharp
EvaluationResult small = spec.Evaluate(new Order { Total = 20 });

Console.WriteLine(small.Details.Count); // 1
```

The list holds conditions, not causes. Under a `Not`, a condition that "failed" can be the reason the whole specification passed. `Trace(...).GetCauses()` accounts for that.

## GetDetailedResult

The same information as one block of text:

```csharp
Console.WriteLine(spec.GetDetailedResult(order));
```

```text
Result: FAILED
Details:
  - Total > 100: PASSED
  - IsPriority: FAILED
```

## Explain

`Explain` turns the specification's expression into text. It needs no object.

```csharp
Console.WriteLine(spec.Explain());
Console.WriteLine(spec.Describe());
```

```text
(Total > 100) AND (IsPriority)
Total > 100 AND IsPriority
```

The first line is `Explain`, the second is `Describe`. `Explain` writes the expression literally:

- It does not use names attached with `Named`.
- A captured variable appears as the compiler's closure, such as `Program+<>c__DisplayClass0_0.minTotal`, not as its value.
- Enum constants appear as numbers, and strings have no quotes.
- Operators other than comparisons, `+`, AND and OR appear by their expression name, such as `Subtract`.

`Describe` handles all four.

## Static helpers

`SpecificationExplainer.Explain(specification)` and `SpecificationExplainer.Evaluate(specification, obj)` are the static methods behind the extensions. Both forms throw `ArgumentNullException` for a null specification.

## Edge cases and limits

- `Evaluate` compiles each condition on every call. It is meant for diagnosing one object, not for filtering a list.
- A specification that uses another operator is evaluated through its expression, so a condition can appear more than once. `a.Xor(b)` becomes `(a AND NOT b) OR (NOT a AND b)`, and `a` is listed twice. `Trace` shows one `XOR` node with two children.
- A null array or string read with `Contains` or `SequenceEqual` counts as empty, as it does in `IsSatisfiedBy`.

### Threads and very long specifications

`Evaluate` and `GetDetailedResult` work for chains of any length and for a single condition with thousands of operands.

- The conditions are checked in order, on the calling thread. `Evaluate` is safe under a lock that the entity's getters also take.
- A very large condition is compiled on a dedicated, short-lived thread with a large stack, then run on the calling thread.
- No thread-pool thread is used, so a capped or fully busy pool does not block the call. The same holds for `Explain` on a deep expression.

## See also

- [Tracing](tracing.md)
- [Describing and visualizing](describing.md)
- [Upgrading from 2.x](../reference/upgrading-from-2x.md)
