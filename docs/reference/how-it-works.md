---
title: "How It Works"
description: "How specifications are stored, combined, evaluated and translated, for contributors and curious readers."
---

This page explains the design behind the public API. You do not need it to use the library. It helps when you write your own specification types, when you extend query evaluation, or when you want to change the library itself.

## The contract

`ISpecification<T>` has two members:

| Member | Used by |
|---|---|
| `ToExpression()` | Query providers, and every feature that reads a rule: traces, analysis, simplification, what-if searches |
| `IsSatisfiedBy(T)` | Checks on one object in memory |

`ToExpression()` is the source of truth. `Specification<T>` implements `IsSatisfiedBy` by compiling that expression. If your own type overrides `IsSatisfiedBy`, keep it equal in meaning to the expression, because callers use both.

## How rules are combined

Combining two specifications produces one lambda with one shared parameter:

```mermaid
flowchart LR
    A["c => c.IsActive"] --> M["parameter rebinding"]
    B["x => x.IsPremium"] --> M
    M --> R["c => c.IsActive && c.IsPremium"]
    R --> S["SQL through a query provider"]
    R --> D["a compiled delegate"]
    R --> T["traces, analysis, simplification"]
```

The parameter of the second lambda is replaced with the parameter of the first. There is no `Expression.Invoke` in the result, and that is what keeps it translatable. The same idea covers rules for related objects: `On(order => order.Customer)` replaces the parameter with the member access `order.Customer`.

Negation, `Xor`, `Implies` and the other operators build the matching expression around the rebound bodies. `Exactly`, `AtLeast` and `AtMost` build a sum of `condition ? 1 : 0` and compare it with the count.

## Compiling once

`IsSatisfiedBy` calls `ToExpression()` every time and compares the tree with the one it compiled last. While the tree has the same structure, the compiled delegate is reused. A specification that returns a different expression later, for example because a value it depends on changed, is compiled again, so the answer is never stale. `Cached()` and `Compile()` skip even the comparison. See [Performance](../core/performance.md).

Very large trees are compiled in parts, so that the generated methods need little stack.

## Reading a rule back

The explaining features work on a `SpecificationNode` tree. It is built from two sources:

- Combinators made by the library are read as objects, which keeps the names given with `Named()`.
- Anything else is decomposed from its expression, after captured variables have been replaced by their values.

A trace evaluates each node of that tree. Logic analysis treats the conditions at its leaves as variables and works out the truth table. [Counterfactuals](../explaining/counterfactuals.md) collect candidate values from the constants in the rule, and check every combination against the real expression, so a suggested change always works.

## Time

Relative dates such as `WithinLastDays(30)` do not store today's date. They store a clock object, and the expression reads the clock when it is evaluated. That is why a specification built at start-up stays correct, why tests can pass their own `TimeProvider`, and how [time travel](../explaining/time-travel.md) can move a rule to another moment: it replaces the clock.

## Query specifications

A query specification holds the state of a whole query. `Include` and `Select` return new objects that share that state, so a fluent chain can change type and still build one query. `Clone()` copies it.

Applying a query runs a list of steps in three phases:

| Phase | Steps |
|---|---|
| Criteria | Query filters, filter, search |
| Shaping | Includes, ordering, provider options |
| Paging | Keyset position, skip and take |

Counting stops after the criteria phase. Any step of your own that changes which rows match must therefore be a criteria step. See [Extending evaluation](../querying/extending-evaluation.md).

## In the repository

| Folder under `src/Masterly.Specification` | Contents |
|---|---|
| `Specifications` | The contract, the operators and the base classes |
| `Composite`, `Builders`, `Pipeline`, `Mapping` | Counting, the builders, conditional rules, related objects |
| `Properties`, `Temporal` | Conditions on properties and dates |
| `Naming`, `Diagnostics`, `Analysis`, `Counterfactuals`, `TimeTravel` | Explaining and analysing |
| `Policies`, `Scoring`, `Async` | Policies, scorecards, asynchronous rules |
| `Dynamic` | Text and JSON filters |
| `Linq`, `Queries`, `Repositories` | LINQ overloads, query specifications, repositories |
| `Performance` | Caching, memoizing, instrumentation |
| `Expressions` | Internal expression tooling shared by the rest |

`src/Masterly.Specification.EntityFrameworkCore` adds the steps and repositories that need Entity Framework Core.

To build the repository you need the .NET 11 SDK. Running all tests also needs the .NET 8 and .NET 10 runtimes:

```bash
dotnet build
dotnet test
```

The documentation site is built from the `docs` folder:

```bash
cd website
npm ci
npm start
```

After a change to the public API, regenerate the API reference from the repository root:

```bash
dotnet build -c Release
dotnet run website/scripts/GenerateApiReference.cs
```
