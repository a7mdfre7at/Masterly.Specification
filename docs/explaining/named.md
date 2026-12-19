---
title: "Named specifications"
description: "Give a specification a business name, a failure message and an error code that show up in traces, descriptions, policies and scorecards."
---

A condition such as `Age >= 18` says what is checked, but not what it is called in your business or what to tell the user when it fails. You can attach a name, a message and a code to any specification. They travel with it when you combine it with others.

```csharp
using Masterly.Specification;

NamedSpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18)
    .Named("Adult")
    .WithMessage("Customer must be 18 or older")
    .WithCode("AGE-001");

ISpecification<Customer> wealthy = Spec.Where<Customer>(c => c.Balance >= 100000).Named("Wealthy");
ISpecification<Customer> eligible = adult.And(wealthy);

Customer sara = new() { Name = "Sara", Age = 16, Balance = 5000 };

Console.WriteLine(eligible.Describe()); // Adult AND Wealthy
Console.WriteLine(string.Join(Environment.NewLine, eligible.Trace(sara).GetFailureReasons()));

public class Customer
{
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public bool IsActive { get; set; }
}
```

```text
Customer must be 18 or older (Age = 16)
Wealthy: Balance >= 100000 was not satisfied (Balance = 5000)
```

## What you can attach

| Method | Sets | Used for |
|---|---|---|
| `Named(name)` | `Name` | The label in descriptions, trees, diagrams and traces |
| `WithMessage(message)` | `Message` | The failure text in traces, exceptions and policies |
| `WithCode(code)` | `Code` | A machine-readable code, reported by policies |

Each method returns a `NamedSpecification<T>`. It is a `Specification<T>`, so the `&`, `|`, `^` and `!` operators work on it. The methods can be called in any order, and calling one again replaces the earlier value. The original specification is never changed.

`NamedSpecification<T>` has these members:

| Member | Meaning |
|---|---|
| `Inner` | The specification it describes |
| `Name`, `Message`, `Code` | The attached values, or `null` |
| `ToString()` | The name, else the message, else the code |

You can also create one directly: `new NamedSpecification<Customer>(inner, "Adult", "Customer must be 18 or older", "AGE-001")`. The message and the code are optional.

The metadata never changes what the specification matches. `IsSatisfiedBy` calls the inner specification, and `ToExpression` returns its expression, so SQL is the same with or without a name.

## Classes name themselves

A class that derives from `Specification<T>` uses its type name without any extra call:

```csharp
ISpecification<Customer> rule = new ActiveCustomer().And(adult);

Console.WriteLine(rule.Describe()); // ActiveCustomer AND Adult
Console.WriteLine(rule.ToTreeString());

public class ActiveCustomer : Specification<Customer>
{
    public override System.Linq.Expressions.Expression<Func<Customer, bool>> ToExpression() => c => c.IsActive;
}
```

```text
AND
|-- ActiveCustomer: IsActive
`-- Adult: Age >= 18
```

If you name such a class as well, both names stay visible. The new name becomes a group around the class:

```csharp
Console.WriteLine(new ActiveCustomer().Named("In good standing").ToTreeString());
```

```text
In good standing (GROUP)
`-- ActiveCustomer: IsActive
```

## Naming a combination

A name on a combined specification stands for the whole of it. In a longer description the name is shown instead of the parts:

```csharp
ISpecification<Customer> premium = adult.And(wealthy).Named("Premium");
ISpecification<Customer> offer = premium.Or(new ActiveCustomer());

Console.WriteLine(offer.Describe()); // Premium OR ActiveCustomer
Console.WriteLine(offer.ToTreeString());
```

```text
OR
|-- Premium (AND)
|   |-- Adult: Age >= 18
|   `-- Wealthy: Balance >= 100000
`-- ActiveCustomer: IsActive
```

A message on a combination works the same way when it fails: the message is reported once, instead of one sentence per condition beneath it.

```csharp
ISpecification<Customer> withMessage = adult.And(wealthy).WithMessage("Not eligible for the premium plan");

foreach (string reason in withMessage.Trace(sara).GetFailureReasons())
    Console.WriteLine(reason);
```

```text
Not eligible for the premium plan
```

## Where the metadata is used

- **[Describe, trees and diagrams](describing.md)** show the name.
- **[Trace](tracing.md)** shows the name, and uses the message as the failure reason.
- **[Policies](../rules/policies.md)** take the rule's name, message and code from it.
- **[Scorecards](../rules/scorecards.md)** use the name as the criterion's name.

`And`, `Or`, `Not` and the other operators keep the names of their operands. So do `Cached()`, `Memoized()` and `Instrumented()`.

## Edge cases and limits

- Anything that builds a new expression from a specification drops the names inside it: `Simplify()`, `AsOf`, `Shifted`, `OnlyWhen` and `SkipWhen` with a delegate, and cross-type methods such as `On`. Name the result instead: `rule.AsOf(instant).Named("Active on 1 April")`.
- Names are not validated and do not have to be unique. A null specification throws `ArgumentNullException`.
- Structural comparison and logic analysis ignore names. Two specifications with the same expression are equal whatever they are called.
- `AsSpecification()` lives in the same extension class. It returns any `ISpecification<T>` as a `Specification<T>`, for the operators and the conversion to an expression. See [Combining](../core/combining.md).

## See also

- [Tracing](tracing.md)
- [Policies](../rules/policies.md)
- [Defining specifications](../core/defining-specifications.md)
