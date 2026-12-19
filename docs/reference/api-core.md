---
title: "API Reference: Core"
sidebar_label: "Core package"
description: "Every public type and member of the Masterly.Specification package, by feature."
---

Everything is in the namespace `Masterly.Specification`. The Entity Framework Core package has [its own page](./api-entity-framework.md).

This page is generated from the assemblies and their XML documentation by `website/scripts/GenerateApiReference.cs`; do not edit it by hand. Members inherited from a base type are listed on the base type.

## Analysis

### SpecificationAnalysis

`sealed class SpecificationAnalysis`

The result of analysing a specification as a propositional formula over its distinct conditions.

| Member | Description |
|---|---|
| `Conditions : IReadOnlyList<string>` | Gets the distinct conditions the specification is built from. Structurally identical conditions are counted once, and a comparison and its opposite (`Age >= 18` and `Age < 18`) count as one condition and its negation. |
| `IsContingent : bool` | Gets a value indicating whether the outcome depends on the object being tested. |
| `IsContradiction : bool` | Gets a value indicating whether the specification can never be satisfied. |
| `IsTautology : bool` | Gets a value indicating whether the specification is satisfied by every object. |
| `RedundantConditions : IReadOnlyList<string>` | Gets the conditions that never change the outcome, whatever the other conditions evaluate to. These can be removed without changing what the specification matches. |
| `SatisfyingAssignments : int` | Gets the number of rows of the truth table for which the specification is satisfied. |
| `TruthTable : IReadOnlyList<TruthTableRow>` | Gets the full truth table, one row per combination of condition outcomes. |
| `ToTruthTableString() : string` | Renders the truth table as text, with a legend naming each condition. |

### SpecificationEqualityComparer of T

`sealed class SpecificationEqualityComparer<T> : IEqualityComparer<ISpecification<T>>`

Compares specifications by the structure of their expressions, so that equal filters can be used as dictionary keys or deduplicated.

| Member | Description |
|---|---|
| `Instance : SpecificationEqualityComparer<T>` | Gets the shared comparer instance. |
| `Equals(ISpecification<T>? x, ISpecification<T>? y) : bool` | Whether both specifications have structurally equal expressions, comparing constants by value. |
| `GetHashCode(ISpecification<T>? obj) : int` | A hash code that is equal for structurally equal specifications. |

### SpecificationInsightExtensions

`static class SpecificationInsightExtensions`

Extension methods that expose the structure of a specification: as a tree, as text, as a diagram, and as a per-node evaluation trace.

| Member | Description |
|---|---|
| `Describe<T>(this ISpecification<T> specification) : string` | Describes the specification in one line of business-readable text, using names where they exist: `Adult AND (Premium OR Location == "Amman")`. |
| `ToMermaid<T>(this ISpecification<T> specification) : string` | Renders the structure of the specification as a Mermaid flowchart. |
| `ToTree<T>(this ISpecification<T> specification) : SpecificationNode` | Returns the logical structure of the specification. Composites built with the library keep the names of their parts; any other specification is decomposed from its expression. |
| `ToTreeString<T>(this ISpecification<T> specification) : string` | Renders the structure of the specification as an indented tree. |
| `Trace<T>(this ISpecification<T> specification, T obj) : SpecificationTrace` | Evaluates every node of the specification against `obj` and reports which conditions passed, which failed, and the member values each one saw. |

### SpecificationLogicExtensions

`static class SpecificationLogicExtensions`

Extension methods that reason about specifications as boolean formulas.

| Member | Description |
|---|---|
| `Analyze<T>(this ISpecification<T> specification) : SpecificationAnalysis` | Analyses the boolean structure of the specification: whether it is always or never satisfied, which conditions are redundant, and its truth table. |
| `Entails<T>(this ISpecification<T> specification, ISpecification<T> other) : bool` | Determines whether every object that satisfies this specification necessarily satisfies `other`. True is a proof; false means it could not be shown. |
| `IsEquivalentTo<T>(this ISpecification<T> specification, ISpecification<T> other) : bool` | Determines whether two specifications have the same outcome for every combination of their conditions. True is a proof of equivalence; false means equivalence could not be shown. |
| `IsMutuallyExclusiveWith<T>(this ISpecification<T> specification, ISpecification<T> other) : bool` | Determines whether no object can satisfy both specifications. True is a proof; false means it could not be shown. |

### SpecificationNode

`sealed class SpecificationNode`

A node in the logical structure of a specification, as returned by `SpecificationInsightExtensions.ToTree`.

| Member | Description |
|---|---|
| `Children : IReadOnlyList<SpecificationNode>` | Gets the child nodes. |
| `Code : string?` | Gets the code attached with `WithCode`, if any. |
| `Condition : LambdaExpression?` | Gets the predicate of a `SpecificationNodeKind.Condition` node; null for composites. |
| `Count : int?` | Gets the required number of satisfied children for cardinality nodes. |
| `Description : string` | Gets the condition text for a leaf, or the operator for a composite. |
| `IsLeaf : bool` | Gets a value indicating whether this node is a single condition. |
| `Kind : SpecificationNodeKind` | Gets the role of this node. |
| `Label : string` | Gets the text shown for this node: the name followed by the description when both exist. |
| `Message : string?` | Gets the failure message attached with `WithMessage`, if any. |
| `Name : string?` | Gets the business name, when the specification was named or is a user-defined class. |
| `DescendantsAndSelf() : IEnumerable<SpecificationNode>` | Enumerates this node and all of its descendants, parents first. |
| `Leaves() : IEnumerable<SpecificationNode>` | Enumerates the conditions at the leaves of this subtree. |

### SpecificationNodeKind

`enum SpecificationNodeKind`

The role a node plays in a specification tree.

| Value | Description |
|---|---|
| `Condition` | A single condition that is not decomposed further. |
| `And` | Every child must be satisfied. |
| `Or` | At least one child must be satisfied. |
| `Not` | The single child must not be satisfied. |
| `Xor` | Exactly one of the two children must be satisfied. |
| `Implies` | If the first child is satisfied, the second must be too. |
| `Iff` | Both children must have the same outcome. |
| `Nand` | The two children must not both be satisfied. |
| `Nor` | Neither child may be satisfied. |
| `AndNot` | The first child must be satisfied and the second must not. |
| `Exactly` | Exactly `SpecificationNode.Count` children must be satisfied. |
| `AtLeast` | At least `SpecificationNode.Count` children must be satisfied. |
| `AtMost` | At most `SpecificationNode.Count` children must be satisfied. |
| `Conditional` | The first child selects which of the other two decides the outcome. |
| `Group` | A named wrapper around a single child. |

### SpecificationSimplificationExtensions

`static class SpecificationSimplificationExtensions`

Extension methods for simplifying and structurally comparing specifications.

| Member | Description |
|---|---|
| `IsStructurallyEqualTo<T>(this ISpecification<T> specification, ISpecification<T>? other) : bool` | Determines whether two specifications produce the same expression tree, ignoring parameter names and comparing captured variables by their current values. |
| `Simplify<T>(this ISpecification<T> specification) : ISpecification<T>` | Returns an equivalent specification with a simpler expression: captured variables are replaced by their current values, constant branches are folded away, duplicate and absorbed conditions are removed, and negated comparisons are rewritten (`!(Age < 18)` becomes `Age >= 18`). |

### SpecificationTrace

`sealed class SpecificationTrace`

The outcome of evaluating one node of a specification against an object, with the outcomes of every node beneath it. Produced by `SpecificationInsightExtensions.Trace`.

| Member | Description |
|---|---|
| `Children : IReadOnlyList<SpecificationTrace>` | Gets the outcomes of the child nodes. Every child is evaluated, including those a short-circuiting evaluation would have skipped, so the report is complete. |
| `Error : Exception?` | Gets the exception thrown while evaluating this condition, if any. A condition that throws is reported as not satisfied. On a composite node, the error of a child that left its outcome undetermined; such a node is reported as not satisfied too. |
| `HasErrors : bool` | Gets a value indicating whether any condition in this subtree threw. |
| `IsSatisfied : bool` | Gets a value indicating whether this node was satisfied. A node whose outcome depends on a condition that threw is not satisfied, whatever operator sits above that condition. |
| `Node : SpecificationNode` | Gets the specification node that was evaluated. |
| `Values : IReadOnlyDictionary<string, object?>` | Gets the values of the members a condition read from the object, keyed by member path. Empty for composite nodes. |
| `DescendantsAndSelf() : IEnumerable<SpecificationTrace>` | Enumerates this trace and all traces beneath it, parents first. |
| `GetCauses() : IReadOnlyList<SpecificationTrace>` | Returns the nodes that decided the outcome: for a failed AND, the children that failed; for a satisfied OR, the children that passed; and so on down to individual conditions. A node that carries a failure message is reported as a whole. |
| `GetFailureReasons() : IReadOnlyList<string>` | Returns one sentence per cause when the specification is not satisfied; empty when it is. |
| `ToMermaid() : string` | Renders the trace as a Mermaid flowchart in which satisfied nodes are green and failed nodes red. |

### TruthTableRow

`sealed class TruthTableRow`

One row of a truth table: an assignment of true or false to each condition and the resulting outcome.

| Member | Description |
|---|---|
| `Result : bool` | Gets the outcome of the specification under this assignment. |
| `Values : IReadOnlyList<bool>` | Gets the value assigned to each condition, in the order of `SpecificationAnalysis.Conditions`. |

## Async

### AsyncSpec

`static class AsyncSpec`

Factory methods for asynchronous specifications.

| Member | Description |
|---|---|
| `All<T>(params IAsyncSpecification<T>[] specifications) : IAsyncSpecification<T>` | Creates a specification satisfied when every given specification is. They are evaluated in order and evaluation stops at the first that is not satisfied. |
| `AnyOf<T>(params IAsyncSpecification<T>[] specifications) : IAsyncSpecification<T>` | Creates a specification satisfied when at least one given specification is. They are evaluated in order and evaluation stops at the first that is satisfied. |
| `Create<T>(Func<T, CancellationToken, ValueTask<bool>> predicate) : IAsyncSpecification<T>` | Creates an asynchronous specification from a delegate. |
| `Create<T>(Func<T, Task<bool>> predicate) : IAsyncSpecification<T>` | Creates an asynchronous specification from a delegate. |

### AsyncSpecificationExtensions

`static class AsyncSpecificationExtensions`

Extension methods for composing and applying asynchronous specifications.

| Member | Description |
|---|---|
| `And<T>(this IAsyncSpecification<T> first, IAsyncSpecification<T> second) : IAsyncSpecification<T>` | Requires both specifications. The second is only evaluated when the first is satisfied, so put the cheap check first. |
| `And<T>(this IAsyncSpecification<T> first, ISpecification<T> second) : IAsyncSpecification<T>` | Requires both specifications. The second is only evaluated when the first is satisfied. |
| `IsSatisfiedByAllAsync<T>(this IAsyncSpecification<T> specification, IEnumerable<T> items, CancellationToken cancellationToken = default) : ValueTask<bool>` | Determines whether every element satisfies the specification, stopping at the first that does not. |
| `IsSatisfiedByAnyAsync<T>(this IAsyncSpecification<T> specification, IEnumerable<T> items, CancellationToken cancellationToken = default) : ValueTask<bool>` | Determines whether any element satisfies the specification, stopping at the first that does. |
| `Not<T>(this IAsyncSpecification<T> specification) : IAsyncSpecification<T>` | Negates an asynchronous specification. |
| `Or<T>(this IAsyncSpecification<T> first, IAsyncSpecification<T> second) : IAsyncSpecification<T>` | Requires either specification. The second is only evaluated when the first is not satisfied. |
| `Or<T>(this IAsyncSpecification<T> first, ISpecification<T> second) : IAsyncSpecification<T>` | Requires either specification. The second is only evaluated when the first is not satisfied. |
| `ToAsync<T>(this ISpecification<T> specification) : IAsyncSpecification<T>` | Adapts a synchronous specification so it can be combined with asynchronous ones. |
| `WhereAsync<T>(this IAsyncEnumerable<T> source, IAsyncSpecification<T> specification, CancellationToken cancellationToken = default) : IAsyncEnumerable<T>` | Filters an asynchronous stream to the elements that satisfy the specification. |
| `WhereAsync<T>(this IEnumerable<T> source, IAsyncSpecification<T> specification, CancellationToken cancellationToken = default) : IAsyncEnumerable<T>` | Filters a sequence to the elements that satisfy the specification, one element at a time. |

### IAsyncSpecification of T

`interface IAsyncSpecification<T>`

A specification whose check needs asynchronous work, such as a database lookup or a call to another service. Asynchronous specifications are evaluated in memory only; they have no expression form.

| Member | Description |
|---|---|
| `IsSatisfiedByAsync(T obj, CancellationToken cancellationToken = default) : ValueTask<bool>` | Determines whether the specification is satisfied by the given object. |

## Builders

### Spec

`static class Spec`

Entry point for fluent specification building.

| Member | Description |
|---|---|
| `Any<T>() : ISpecification<T>` | Creates a specification that always returns true. |
| `For<T>() : SpecificationBuilder<T>` | Creates a new specification builder for the specified type. |
| `FromJson<T>(string json, SpecificationParseOptions? options = default) : ISpecification<T>` | Builds a specification from filter JSON, for example `{"logic":"and","rules":[{"field":"Age","operator":"ge","value":18}]}`. |
| `None<T>() : ISpecification<T>` | Creates a specification that always returns false. |
| `Parameterized<T, TParam>(Expression<Func<T, TParam, bool>> expression) : ParameterizedSpecification<T, TParam>` | Creates a specification template with one input that is supplied later through `ParameterizedSpecification.Bind`. |
| `Parse<T>(string filter, SpecificationParseOptions? options = default) : ISpecification<T>` | Builds a specification from a filter written as text, for example `Age >= 18 and (Country == 'JO' or Name startswith 'A')`. |
| `Query<T>() : QuerySpecification<T>` | Starts a query specification: a filter together with ordering, paging and an optional projection. |
| `TryParse<T>(string filter, out ISpecification<T>? specification, out string? error, SpecificationParseOptions? options = default) : bool` | Attempts to build a specification from a filter written as text. |
| `Where<T>(Expression<Func<T, bool>> predicate) : ISpecification<T>` | Creates a specification from a predicate expression. |

### SpecificationBuilder of T

`class SpecificationBuilder<T>`

Fluent builder for creating specifications without defining classes.

| Member | Description |
|---|---|
| `And(Expression<Func<T, bool>> predicate) : SpecificationBuilder<T>` | Adds an AND condition to the specification. |
| `And(ISpecification<T> specification) : SpecificationBuilder<T>` | Adds an AND condition with another specification. |
| `And(Specification<T> specification) : SpecificationBuilder<T>` | Adds an AND condition with another specification. |
| `AndNot(Expression<Func<T, bool>> predicate) : SpecificationBuilder<T>` | Adds an AND NOT condition to the specification. |
| `AndNot(ISpecification<T> specification) : SpecificationBuilder<T>` | Adds an AND NOT condition with another specification. |
| `AndNot(Specification<T> specification) : SpecificationBuilder<T>` | Adds an AND NOT condition with another specification. |
| `Build() : ISpecification<T>` | Builds the final specification. |
| `Group(Func<SpecificationBuilder<T>, SpecificationBuilder<T>> groupBuilder) : SpecificationBuilder<T>` | Groups the current specification with parentheses (for clarity in complex expressions). |
| `Not() : SpecificationBuilder<T>` | Negates the current specification. |
| `Or(Expression<Func<T, bool>> predicate) : SpecificationBuilder<T>` | Adds an OR condition to the specification. |
| `Or(ISpecification<T> specification) : SpecificationBuilder<T>` | Adds an OR condition with another specification. |
| `Or(Specification<T> specification) : SpecificationBuilder<T>` | Adds an OR condition with another specification. |
| `OrGroup(Func<SpecificationBuilder<T>, SpecificationBuilder<T>> groupBuilder) : SpecificationBuilder<T>` | Creates a grouped OR expression. |
| `Where(Expression<Func<T, bool>> predicate) : SpecificationBuilder<T>` | Starts the specification with a predicate. |
| `Xor(Expression<Func<T, bool>> predicate) : SpecificationBuilder<T>` | Adds an XOR condition to the specification. |
| `Xor(ISpecification<T> specification) : SpecificationBuilder<T>` | Adds an XOR condition with another specification. |
| `Xor(Specification<T> specification) : SpecificationBuilder<T>` | Adds an XOR condition with another specification. |
| `implicit operator(SpecificationBuilder<T> builder) : Specification<T>` | Implicitly converts the builder to a specification. |

## Composite

### AllSpecification of T

`class AllSpecification<T> : Specification<T>`

Represents a specification where ALL of the given specifications must be satisfied.

| Member | Description |
|---|---|
| `new AllSpecification<T>(params ISpecification<T>[] specifications)` | Creates the object. |
| `new AllSpecification<T>(IEnumerable<ISpecification<T>> specifications)` | Creates the object. |
| `Specifications : IReadOnlyList<ISpecification<T>>` | The specifications being combined, in the order they were given. |

### AnyOfSpecification of T

`class AnyOfSpecification<T> : Specification<T>`

Represents a specification where ANY of the given specifications must be satisfied.

| Member | Description |
|---|---|
| `new AnyOfSpecification<T>(params ISpecification<T>[] specifications)` | Creates the object. |
| `new AnyOfSpecification<T>(IEnumerable<ISpecification<T>> specifications)` | Creates the object. |
| `Specifications : IReadOnlyList<ISpecification<T>>` | The specifications being combined, in the order they were given. |

### AtLeastSpecification of T

`class AtLeastSpecification<T> : Specification<T>`

Represents a specification where AT LEAST N of the given specifications must be satisfied.

| Member | Description |
|---|---|
| `new AtLeastSpecification<T>(int count, params ISpecification<T>[] specifications)` | Creates the object. |
| `new AtLeastSpecification<T>(int count, IEnumerable<ISpecification<T>> specifications)` | Creates the object. |
| `Count : int` | The smallest number of specifications that must be satisfied. |
| `Specifications : IReadOnlyList<ISpecification<T>>` | The specifications being combined, in the order they were given. |

### AtMostSpecification of T

`class AtMostSpecification<T> : Specification<T>`

Represents a specification where AT MOST N of the given specifications must be satisfied.

| Member | Description |
|---|---|
| `new AtMostSpecification<T>(int count, params ISpecification<T>[] specifications)` | Creates the object. |
| `new AtMostSpecification<T>(int count, IEnumerable<ISpecification<T>> specifications)` | Creates the object. |
| `Count : int` | The largest number of specifications that may be satisfied. |
| `Specifications : IReadOnlyList<ISpecification<T>>` | The specifications being combined, in the order they were given. |

### ExactlySpecification of T

`class ExactlySpecification<T> : Specification<T>`

Represents a specification where EXACTLY N of the given specifications must be satisfied.

| Member | Description |
|---|---|
| `new ExactlySpecification<T>(int count, params ISpecification<T>[] specifications)` | Creates the object. |
| `new ExactlySpecification<T>(int count, IEnumerable<ISpecification<T>> specifications)` | Creates the object. |
| `Count : int` | The number of specifications that must be satisfied. |
| `Specifications : IReadOnlyList<ISpecification<T>>` | The specifications being combined, in the order they were given. |

### Specifications

`static class Specifications`

Static factory for creating N-ary composite specifications.

| Member | Description |
|---|---|
| `All<T>(params ISpecification<T>[] specifications) : ISpecification<T>` | Creates a specification where ALL of the given specifications must be satisfied. |
| `All<T>(IEnumerable<ISpecification<T>> specifications) : ISpecification<T>` | Creates a specification where ALL of the given specifications must be satisfied. |
| `AnyOf<T>(params ISpecification<T>[] specifications) : ISpecification<T>` | Creates a specification where ANY of the given specifications must be satisfied. |
| `AnyOf<T>(IEnumerable<ISpecification<T>> specifications) : ISpecification<T>` | Creates a specification where ANY of the given specifications must be satisfied. |
| `AtLeast<T>(int count, params ISpecification<T>[] specifications) : ISpecification<T>` | Creates a specification where AT LEAST N of the given specifications must be satisfied. |
| `AtLeast<T>(int count, IEnumerable<ISpecification<T>> specifications) : ISpecification<T>` | Creates a specification where AT LEAST N of the given specifications must be satisfied. |
| `AtMost<T>(int count, params ISpecification<T>[] specifications) : ISpecification<T>` | Creates a specification where AT MOST N of the given specifications must be satisfied. |
| `AtMost<T>(int count, IEnumerable<ISpecification<T>> specifications) : ISpecification<T>` | Creates a specification where AT MOST N of the given specifications must be satisfied. |
| `Exactly<T>(int count, params ISpecification<T>[] specifications) : ISpecification<T>` | Creates a specification where EXACTLY N of the given specifications must be satisfied. |
| `Exactly<T>(int count, IEnumerable<ISpecification<T>> specifications) : ISpecification<T>` | Creates a specification where EXACTLY N of the given specifications must be satisfied. |
| `NoneOf<T>(params ISpecification<T>[] specifications) : ISpecification<T>` | Creates a specification where NONE of the given specifications must be satisfied. |
| `NoneOf<T>(IEnumerable<ISpecification<T>> specifications) : ISpecification<T>` | Creates a specification where NONE of the given specifications must be satisfied. |

## Counterfactuals

### Counterfactual

`sealed class Counterfactual`

A set of member changes that, applied together, gives an object the outcome that was asked for. Every counterfactual is verified against the specification's expression before it is reported.

| Member | Description |
|---|---|
| `Breaks : IReadOnlyList<string>` | Gets the conditions that the object meets now and would fail after the changes: side effects that the specification tolerates, but that may matter to whoever acts on the suggestion. |
| `Changes : IReadOnlyList<MemberChange>` | Gets the changes, in the order the members appear in the specification. |
| `Satisfies : IReadOnlyList<string>` | Gets the conditions that the object fails now and would meet after the changes. |

### CounterfactualExtensions

`static class CounterfactualExtensions`

Counterfactual explanations: instead of saying why an object fails a specification, say what would have to change for it to pass.

| Member | Description |
|---|---|
| `HowToComply<T>(this Policy<T> policy, T obj, Action<CounterfactualOptions<T>>? configure = default) : CounterfactualResult` | Finds the smallest sets of member changes that would make the object meet every rule of `RuleSeverity.Error` severity. |
| `HowToSatisfy<T>(this ISpecification<T> specification, T obj, Action<CounterfactualOptions<T>>? configure = default) : CounterfactualResult` | Finds the smallest sets of member changes that would make the object satisfy the specification, such as "Income: 42000 -> 50000" or "HasCoSigner: false -> true". |
| `HowToViolate<T>(this ISpecification<T> specification, T obj, Action<CounterfactualOptions<T>>? configure = default) : CounterfactualResult` | Finds the smallest sets of member changes that would make the object stop satisfying the specification: how fragile its current outcome is. |
| `NearMisses<T>(this IEnumerable<T> source, ISpecification<T> specification, Action<CounterfactualOptions<T>>? configure = default) : IEnumerable<NearMiss<T>>` | Finds the items that fail the specification but would satisfy it after at most `CounterfactualOptions.MaxChanges` member changes (one by default), together with those changes. Null items are skipped. |

### CounterfactualOptions of T

`sealed class CounterfactualOptions<T>`

Limits the changes a counterfactual search may propose, so that every suggestion is one the person or process receiving it could actually carry out.

| Member | Description |
|---|---|
| `MaxChanges : int` | Gets or sets the largest number of members a single suggestion may change, from 1 to 6. The default is 3, or 1 for `NearMisses`. |
| `Consider<TMember>(Expression<Func<T, TMember>> member, params IEnumerable<TMember> values) : CounterfactualOptions<T>` | Adds values the search tries for the member, beyond the ones it reads from the specification. |
| `Freeze<TMember>(Expression<Func<T, TMember>> member) : CounterfactualOptions<T>` | Never proposes a change to the member: a date of birth, a country of residence. |
| `OnlyDecrease<TMember>(Expression<Func<T, TMember>> member) : CounterfactualOptions<T>` | Only proposes values smaller than the current one: a debt that can be paid down. |
| `OnlyIncrease<TMember>(Expression<Func<T, TMember>> member) : CounterfactualOptions<T>` | Only proposes values greater than the current one: an age, a number of years of service. |

### CounterfactualResult

`sealed class CounterfactualResult`

The answer to "what would it take?": the smallest sets of member changes that give an object the outcome that was asked for, best first.

| Member | Description |
|---|---|
| `Alternatives : IReadOnlyList<Counterfactual>` | Gets the alternatives, fewest changes first and then the smallest changes. None of them is a superset of another: each one is minimal. |
| `Best : Counterfactual?` | Gets the best alternative, or null when there is none. |
| `IsAchievable : bool` | Gets a value indicating whether the outcome is already there or can be reached. |
| `IsAlreadyAchieved : bool` | Gets a value indicating whether the object already has the outcome, so no change is needed. |
| `IsExhaustive : bool` | Gets a value indicating whether every combination of up to `CounterfactualResult.MaxChanges` members was tried. False when the search stopped at its evaluation budget. |
| `MaxChanges : int` | Gets the largest number of members a single alternative was allowed to change. |

### MemberChange

`sealed class MemberChange`

One member's change within a `Counterfactual`.

| Member | Description |
|---|---|
| `From : object?` | Gets the member's current value. |
| `IsExample : bool` | Gets a value indicating whether `MemberChange.To` is merely one of many values that would do, such as an empty string standing for "any value other than null". |
| `Member : string` | Gets the member path, such as `Address.City`. |
| `To : object?` | Gets the proposed value: the closest value that achieves the outcome, as far as the search can tell. |

### NearMiss of T

`sealed class NearMiss<T>`

An item that fails a specification but would satisfy it after a few member changes.

| Member | Description |
|---|---|
| `Best : Counterfactual` | Gets the best way the item could come to satisfy the specification. |
| `Item : T` | Gets the item. |
| `Result : CounterfactualResult` | Gets every way the item could come to satisfy the specification. |

## Diagnostics

### EvaluationDetail

`class EvaluationDetail`

Details about a single condition evaluation.

| Member | Description |
|---|---|
| `new EvaluationDetail(string condition, bool passed, object? actualValue = default, object? expectedValue = default)` | Details about a single condition evaluation. |
| `ActualValue : object?` | The value the condition read, or `null` when it was not captured. |
| `Condition : string` | The condition as readable text. |
| `ExpectedValue : object?` | The value the condition compared with, or `null` when it was not captured. |
| `Passed : bool` | Whether the condition held. |

### EvaluationResult

`class EvaluationResult`

Contains detailed evaluation results with reasons for pass/fail.

| Member | Description |
|---|---|
| `new EvaluationResult(bool isSatisfied, IEnumerable<EvaluationDetail>? details)` | Contains detailed evaluation results with reasons for pass/fail. |
| `Details : IReadOnlyList<EvaluationDetail>` | The conditions that were evaluated, in order. Conditions that were not reached are left out. |
| `IsSatisfied : bool` | Whether the object satisfies the specification. |
| `Summary : string` | `PASSED` or `FAILED`. |
| `GetFailureReasons() : IEnumerable<string>` | Returns the text of every condition that did not hold. |
| `GetPassedConditions() : IEnumerable<string>` | Returns the text of every condition that held. |

### SpecificationDiagnosticsExtensions

`static class SpecificationDiagnosticsExtensions`

Extension methods for specification diagnostics.

| Member | Description |
|---|---|
| `Evaluate<T>(this ISpecification<T> specification, T obj) : EvaluationResult` | Evaluates the specification against an object and returns detailed results. |
| `Explain<T>(this ISpecification<T> specification) : string` | Generates a human-readable explanation of the specification. |
| `GetDetailedResult<T>(this ISpecification<T> specification, T obj) : string` | Gets a detailed breakdown of why the specification passed or failed. |

### SpecificationExplainer

`static class SpecificationExplainer`

Generates human-readable explanations of specifications.

| Member | Description |
|---|---|
| `Evaluate<T>(ISpecification<T> specification, T obj) : EvaluationResult` | Evaluates the specification and returns detailed results. |
| `Explain<T>(ISpecification<T> specification) : string` | Generates a human-readable explanation of the specification. |

## Dynamic

### FilterRule

`sealed class FilterRule`

A serializable description of a filter: either a single condition on a field or a group of rules joined by AND or OR. It is the common model behind the text filter language and the JSON format, and converts to and from specifications.

| Member | Description |
|---|---|
| `Field : string?` | Gets or sets the member path a condition tests, such as `Age` or `Address.City`. |
| `IsGroup : bool` | Gets a value indicating whether this rule is a group of other rules. |
| `Logic : string?` | Gets or sets how the rules of a group are joined: `and` (the default) or `or`. |
| `Not : bool` | Gets or sets a value indicating whether the rule is negated. |
| `Operator : string?` | Gets or sets the operator of a condition. Defaults to equality when omitted. |
| `Rules : List<FilterRule>?` | Gets or sets the rules of a group. |
| `Value : object?` | Gets or sets the value a condition compares against: a scalar, or a list for `in` and `between`. |
| `static And(params FilterRule[] rules) : FilterRule` | Creates a group whose rules must all hold. |
| `static Condition(string field, string? operator, object? value = default) : FilterRule` | Creates a condition on a field. |
| `static FromJson(string json) : FilterRule` | Reads a rule from JSON, for example `{"logic":"and","rules":[{"field":"Age","operator":"ge","value":18}]}`. |
| `Negate() : FilterRule` | Returns a copy of this rule with its negation flipped. |
| `static Or(params FilterRule[] rules) : FilterRule` | Creates a group of which at least one rule must hold. |
| `static Parse(string filter) : FilterRule` | Parses a filter written in the text filter language, for example `Age >= 18 and (Country == 'JO' or Tags contains 'vip')`. |
| `ToJson(bool indented = false) : string` | Writes the rule as JSON. |
| `ToSpecification<T>(SpecificationParseOptions? options = default) : ISpecification<T>` | Builds a specification for `T` from this rule. |

### SpecificationParseException

`class SpecificationParseException : FormatException`

Thrown when a filter cannot be parsed or cannot be applied to the target type.

| Member | Description |
|---|---|
| `new SpecificationParseException(string message)` | Creates the object. |
| `new SpecificationParseException(string message, Exception innerException)` | Creates the object. |
| `new SpecificationParseException(string message, int position)` | Creates the object. |
| `Position : int?` | Gets the zero-based character position in the filter text where parsing failed, when known. |

### SpecificationParseOptions

`sealed class SpecificationParseOptions`

Controls how filters written as text or JSON are turned into specifications.

| Member | Description |
|---|---|
| `AllowedFields : ICollection<string>?` | Gets or sets the member paths a filter may reference. When null, every public property and field is allowed. Set this when filters come from untrusted input. |
| `IgnoreCase : bool` | Gets or sets a value indicating whether string comparisons ignore case. The comparison is done by lower-casing both sides, which query providers can translate. |
| `NullSafeNavigation : bool` | Gets or sets a value indicating whether a condition on a nested path such as `Address.City` first checks that `Address` is not null. Useful for in-memory evaluation; leave off when a query provider handles null navigation itself. |
| `ParameterizeValues : bool` | Gets or sets a value indicating whether values are embedded so that query providers send them as parameters rather than literals. Defaults to true. |

### SpecificationSerializationExtensions

`static class SpecificationSerializationExtensions`

Extension methods that convert specifications to filter rules, filter text and JSON.

| Member | Description |
|---|---|
| `ToFilterRule<T>(this ISpecification<T> specification) : FilterRule` | Converts the specification to a `FilterRule` that can be stored, sent to another process, and turned back into a specification. |
| `ToFilterString<T>(this ISpecification<T> specification) : string` | Writes the specification in the text filter language accepted by `Spec.Parse`. |
| `ToJson<T>(this ISpecification<T> specification, bool indented = false) : string` | Writes the specification as filter JSON accepted by `Spec.FromJson`. |
| `TryToFilterRule<T>(this ISpecification<T> specification, out FilterRule? rule) : bool` | Attempts to convert the specification to a `FilterRule`. |

## LINQ

### SpecificationLinqExtensions

`static class SpecificationLinqExtensions`

LINQ operators that accept specifications directly, for both query providers and in-memory sequences.

| Member | Description |
|---|---|
| `All<T>(this IQueryable<T> source, ISpecification<T> specification) : bool` | Determines whether every element of a query satisfies the specification. |
| `All<T>(this IQueryable<T> source, Specification<T> specification) : bool` | Determines whether every element of a query satisfies the specification. |
| `All<T>(this IEnumerable<T> source, ISpecification<T> specification) : bool` | Determines whether every element of a sequence satisfies the specification. |
| `Any<T>(this IQueryable<T> source, ISpecification<T> specification) : bool` | Determines whether any element of a query satisfies the specification. |
| `Any<T>(this IQueryable<T> source, Specification<T> specification) : bool` | Determines whether any element of a query satisfies the specification. |
| `Any<T>(this IEnumerable<T> source, ISpecification<T> specification) : bool` | Determines whether any element of a sequence satisfies the specification. |
| `Count<T>(this IQueryable<T> source, ISpecification<T> specification) : int` | Counts the elements of a query that satisfy the specification. |
| `Count<T>(this IQueryable<T> source, Specification<T> specification) : int` | Counts the elements of a query that satisfy the specification. |
| `Count<T>(this IEnumerable<T> source, ISpecification<T> specification) : int` | Counts the elements of a sequence that satisfy the specification. |
| `Partition<T>(this IEnumerable<T> source, ISpecification<T> specification) : ValueTuple<IReadOnlyList<T>, IReadOnlyList<T>>` | Splits a sequence in one pass into the elements that satisfy the specification and those that do not. |
| `Where<T>(this IQueryable<T> source, ISpecification<T> specification) : IQueryable<T>` | Filters a query to the elements that satisfy the specification. |
| `Where<T>(this IQueryable<T> source, Specification<T> specification) : IQueryable<T>` | Filters a query to the elements that satisfy the specification. |
| `Where<T>(this IEnumerable<T> source, ISpecification<T> specification) : IEnumerable<T>` | Filters a sequence to the elements that satisfy the specification. |
| `WhereNot<T>(this IQueryable<T> source, ISpecification<T> specification) : IQueryable<T>` | Filters a query to the elements that do not satisfy the specification. |
| `WhereNot<T>(this IEnumerable<T> source, ISpecification<T> specification) : IEnumerable<T>` | Filters a sequence to the elements that do not satisfy the specification. |

## Mapping

### ParameterizedSpecification of T, TParam

`sealed class ParameterizedSpecification<T, TParam>`

A specification template with one input that is supplied later, such as the current tenant, the signed-in user or a threshold from configuration.

| Member | Description |
|---|---|
| `new ParameterizedSpecification<T, TParam>(Expression<Func<T, TParam, bool>> expression)` | A specification template with one input that is supplied later, such as the current tenant, the signed-in user or a threshold from configuration. |
| `Expression : Expression<Func<T, TParam, bool>>` | Gets the two-parameter expression this template was created from. |
| `Bind(TParam value) : ISpecification<T>` | Produces a specification with the parameter fixed to `value`. Query providers receive the value as a query parameter, not as a literal. |
| `Bind(Func<TParam> valueProvider) : ISpecification<T>` | Produces a specification that asks `valueProvider` for the value every time it is evaluated or translated, so one long-lived instance always reflects the current value. |

### SpecificationMappingExtensions

`static class SpecificationMappingExtensions`

Extension methods that re-target a specification written for one type so it applies to another: a parent object, a collection on a parent, a derived type or a base type. The results are plain expressions with no invocations, so query providers can translate them.

| Member | Description |
|---|---|
| `ForAll<TParent, T>(this ISpecification<T> specification, Expression<Func<TParent, IEnumerable<T>>> collection) : ISpecification<TParent>` | Requires every element of a collection on the parent to satisfy the specification. An empty collection satisfies it. |
| `ForAny<TParent, T>(this ISpecification<T> specification, Expression<Func<TParent, IEnumerable<T>>> collection) : ISpecification<TParent>` | Requires at least one element of a collection on the parent to satisfy the specification: `highValue.ForAny((Customer c) => c.Orders)`. |
| `ForNone<TParent, T>(this ISpecification<T> specification, Expression<Func<TParent, IEnumerable<T>>> collection) : ISpecification<TParent>` | Requires that no element of a collection on the parent satisfies the specification. |
| `Narrow<TBase, TDerived>(this ISpecification<TBase> specification) : ISpecification<TDerived>` | Re-types a specification written for a base type so it can be combined with specifications for a derived type: `isAlive.Narrow<Animal, Dog>()`. |
| `On<TParent, T>(this ISpecification<T> specification, Expression<Func<TParent, T>> selector) : ISpecification<TParent>` | Applies a specification for `T` to the `T` reached from a parent object: `inAmman.On((Customer c) => c.Address)`. |
| `Widen<TDerived, TBase>(this ISpecification<TDerived> specification) : ISpecification<TBase>` | Lifts a specification written for a derived type to its base type. The result is satisfied only by objects that are a `TDerived` and satisfy the specification: `isPuppy.Widen<Dog, Animal>()`. |

## Naming

### NamedSpecification of T

`class NamedSpecification<T> : Specification<T>`

Attaches a business name, a failure message and an error code to a specification. The metadata travels with the specification through composition and shows up in traces, trees, diagrams and policy violations. It does not change what the specification matches.

| Member | Description |
|---|---|
| `new NamedSpecification<T>(ISpecification<T> specification, string? name, string? message = default, string? code = default)` | Attaches a business name, a failure message and an error code to a specification, without changing what it matches. |
| `Code : string?` | Gets the machine-readable code reported when the specification is not satisfied. |
| `Inner : ISpecification<T>` | Gets the decorated specification. |
| `Message : string?` | Gets the message reported when the specification is not satisfied. |
| `Name : string?` | Gets the business name, for example "Adult". |

### SpecificationNamingExtensions

`static class SpecificationNamingExtensions`

Extension methods that attach descriptive metadata to specifications.

| Member | Description |
|---|---|
| `AsSpecification<T>(this ISpecification<T> specification) : Specification<T>` | Returns the specification as a `Specification`, which enables the `&`, `\|`, `^` and `!` operators and the implicit conversion to an expression. |
| `Named<T>(this ISpecification<T> specification, string name) : NamedSpecification<T>` | Gives the specification a business name. |
| `WithCode<T>(this ISpecification<T> specification, string code) : NamedSpecification<T>` | Sets the machine-readable code reported when the specification is not satisfied. |
| `WithMessage<T>(this ISpecification<T> specification, string message) : NamedSpecification<T>` | Sets the message reported when the specification is not satisfied. |

## Performance

### CachedSpecification of T

`class CachedSpecification<T> : Specification<T>`

A specification wrapper that caches the compiled expression for improved performance.

| Member | Description |
|---|---|
| `new CachedSpecification<T>(ISpecification<T> specification)` | Creates the object. |
| `CompiledPredicate : Func<T, bool>` | Gets the compiled delegate for direct invocation. |

### InstrumentedSpecification of T

`sealed class InstrumentedSpecification<T> : Specification<T>`

Wraps a specification and counts how often it is evaluated in memory, how often it is satisfied and how long it takes. Queries built from `InstrumentedSpecification.ToExpression` run in the provider and are not counted.

| Member | Description |
|---|---|
| `new InstrumentedSpecification<T>(ISpecification<T> specification, Action<T, bool, TimeSpan>? onEvaluated = default)` | Creates the object. |
| `Statistics : SpecificationStatistics` | Gets the counters collected so far. |

### PerformanceExtensions

`static class PerformanceExtensions`

Extension methods for specification performance optimization.

| Member | Description |
|---|---|
| `Cached<T>(this ISpecification<T> specification) : CachedSpecification<T>` | Wraps the specification in a cached version for improved performance when evaluating the same specification multiple times. |
| `Compile<T>(this ISpecification<T> specification) : Func<T, bool>` | Compiles the specification to a delegate for maximum performance. Use this when you need to evaluate the specification many times on different objects. |
| `Instrumented<T>(this ISpecification<T> specification, Action<T, bool, TimeSpan>? onEvaluated = default) : InstrumentedSpecification<T>` | Wraps the specification so that every in-memory evaluation is counted and timed. Read the totals from `InstrumentedSpecification.Statistics`. |
| `Memoized<T>(this ISpecification<T> specification) : ISpecification<T>` | Creates a memoized version of the specification that caches results by object. Useful when the same objects are evaluated multiple times. |

### SpecificationStatistics

`sealed class SpecificationStatistics`

Running totals for an `InstrumentedSpecification`. Safe to read while the specification is being evaluated on other threads.

| Member | Description |
|---|---|
| `AverageTime : TimeSpan` | Gets the mean time per evaluation; zero before the first evaluation. |
| `Evaluations : long` | Gets the number of completed evaluations, excluding those that threw. |
| `Failures : long` | Gets the number of evaluations that threw an exception. |
| `SatisfactionRate : double` | Gets the fraction of evaluations that were satisfied, from 0 to 1; zero before the first evaluation. |
| `Satisfied : long` | Gets the number of evaluations that were satisfied. |
| `TotalTime : TimeSpan` | Gets the total time spent evaluating. |
| `Unsatisfied : long` | Gets the number of evaluations that were not satisfied. |
| `Reset() : void` | Sets every counter back to zero. |

## Pipeline

### ConditionalSpecificationBuilder of T

`class ConditionalSpecificationBuilder<T>`

Builder for conditional specifications.

| Member | Description |
|---|---|
| `Otherwise(ISpecification<T> specification) : ISpecification<T>` | Specifies the specification to apply when the condition is false. |
| `OtherwiseFail() : ISpecification<T>` | Uses NoneSpecification when the condition is false (always fails). |
| `OtherwisePass() : ISpecification<T>` | Uses AnySpecification when the condition is false (always passes). |

### ConditionalSpecification of T

`class ConditionalSpecification<T> : Specification<T>`

A specification that applies different specifications based on a condition.

| Member | Description |
|---|---|
| `new ConditionalSpecification<T>(Func<T, bool> condition, ISpecification<T> whenTrue, ISpecification<T>? whenFalse = default)` | Creates the object. |

### PipelineExtensions

`static class PipelineExtensions`

Extension methods for specification pipelines and conditional specifications.

| Member | Description |
|---|---|
| `AndThen<T>(this ISpecification<T> first, Func<ISpecification<T>> second) : ISpecification<T>` | Combines specifications with short-circuit AND logic. If the first specification fails, the second is not evaluated. |
| `AsOptional<T>(this ISpecification<T>? specification) : ISpecification<T>` | Converts a specification to an optional specification that can be null. When null, the specification passes. |
| `Chain<T>(this ISpecification<T> first, params ISpecification<T>[] others) : ISpecification<T>` | Chains multiple specifications together, applying them in sequence. |
| `OnlyWhen<T>(this ISpecification<T> specification, bool condition) : ISpecification<T>` | Applies the specification only when a boolean condition is true, otherwise passes. |
| `OnlyWhen<T>(this ISpecification<T> specification, Func<bool> condition) : ISpecification<T>` | Applies the specification only while `condition` returns true, otherwise passes. |
| `OrElse<T>(this ISpecification<T> first, Func<ISpecification<T>> second) : ISpecification<T>` | Combines specifications with short-circuit OR logic. If the first specification passes, the second is not evaluated. |
| `SkipWhen<T>(this ISpecification<T> specification, bool condition) : ISpecification<T>` | Skips this specification when the condition is true. |
| `SkipWhen<T>(this ISpecification<T> specification, Func<bool> condition) : ISpecification<T>` | Skips this specification while `condition` returns true, otherwise applies it. |
| `When<T>(Func<T, bool> condition, ISpecification<T> thenSpec) : ConditionalSpecificationBuilder<T>` | Applies an additional specification only when the condition is met (starting fresh). |
| `When<T>(this ISpecification<T> specification, Func<T, bool> condition, ISpecification<T> thenSpec) : ConditionalSpecificationBuilder<T>` | Applies an additional specification only when the condition is met. |

## Policies

### Policy

`static class Policy`

Entry point for building policies.

| Member | Description |
|---|---|
| `For<T>(string? name = default) : Policy<T>` | Starts a policy for `T`. |

### PolicyResult

`sealed class PolicyResult`

The outcome of checking an object against a `Policy`.

| Member | Description |
|---|---|
| `Errors : IEnumerable<PolicyViolation>` | Gets the violations that make the object fail the policy. |
| `IsSatisfied : bool` | Gets a value indicating whether the object satisfies the policy, meaning it broke no rule of `RuleSeverity.Error` severity. |
| `Notices : IEnumerable<PolicyViolation>` | Gets the violations of informational rules. |
| `PolicyName : string?` | Gets the name of the policy that was evaluated. |
| `Violations : IReadOnlyList<PolicyViolation>` | Gets every rule the object did not meet, of any severity, in rule order. |
| `Warnings : IEnumerable<PolicyViolation>` | Gets the violations reported as warnings. |
| `ThrowIfFailed() : void` | Throws when the object does not satisfy the policy. |

### PolicyRule of T

`sealed class PolicyRule<T>`

One rule of a `Policy`: a specification together with what to report when it is not met.

| Member | Description |
|---|---|
| `Code : string?` | Gets the machine-readable code of the rule. |
| `Message : string` | Gets the message reported when the rule is not met. |
| `Name : string?` | Gets the name of the rule, taken from a named specification when one was supplied. |
| `Severity : RuleSeverity` | Gets the severity of a violation of this rule. |
| `Specification : ISpecification<T>` | Gets the specification the object must satisfy. |

### PolicyViolation

`sealed class PolicyViolation`

A rule that an object did not meet.

| Member | Description |
|---|---|
| `Code : string?` | Gets the code of the rule that was broken, if it has one. |
| `Message : string` | Gets the message describing the violation. |
| `RuleName : string?` | Gets the name of the rule that was broken, if it has one. |
| `Severity : RuleSeverity` | Gets the severity of the violation. |

### PolicyViolationException

`class PolicyViolationException : SpecificationNotSatisfiedException`

Thrown when an object is required to satisfy a policy and does not.

| Member | Description |
|---|---|
| `new PolicyViolationException(PolicyResult result)` | Thrown when an object is required to satisfy a policy and does not. |
| `Result : PolicyResult` | Gets the full evaluation result, including warnings. |

### Policy of T

`sealed class Policy<T>`

A named set of rules that reports every rule an object breaks, not just whether it passes. Each rule is an ordinary specification, so the same rules can also filter a query.

| Member | Description |
|---|---|
| `new Policy<T>(string? name = default)` | A named set of rules that reports every rule an object breaks, not just whether it passes. Each rule is an ordinary specification, so the same rules can also filter a query. |
| `Name : string?` | Gets the name of the policy. |
| `Rules : IReadOnlyList<PolicyRule<T>>` | Gets the rules in the order they were added. |
| `EnsureSatisfiedBy(T obj) : void` | Throws when the object breaks a rule of `RuleSeverity.Error` severity. |
| `Evaluate(T obj) : PolicyResult` | Checks the object against every rule and reports all the rules it breaks. |
| `Forbid(ISpecification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds a rule the object must not satisfy. |
| `Forbid(Expression<Func<T, bool>> predicate, string? message = default, string? code = default) : Policy<T>` | Adds a rule the object must not satisfy. |
| `Forbid(Specification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds a rule the object must not satisfy. |
| `Include(Policy<T> other) : Policy<T>` | Adds every rule of another policy. |
| `Inform(ISpecification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds an informational rule: it is reported with `RuleSeverity.Info` when not met, and never makes the object fail the policy. |
| `Inform(Expression<Func<T, bool>> predicate, string? message = default, string? code = default) : Policy<T>` | Adds an informational rule: it is reported with `RuleSeverity.Info` when not met, and never makes the object fail the policy. |
| `Inform(Specification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds an informational rule: it is reported with `RuleSeverity.Info` when not met, and never makes the object fail the policy. |
| `IsSatisfiedBy(T obj) : bool` | Determines whether the object meets every rule of `RuleSeverity.Error` severity. |
| `Require(ISpecification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds a rule the object must satisfy. |
| `Require(Expression<Func<T, bool>> predicate, string? message = default, string? code = default) : Policy<T>` | Adds a rule the object must satisfy. |
| `Require(Specification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds a rule the object must satisfy. |
| `ToSpecification() : ISpecification<T>` | Returns a single specification that is satisfied exactly when the policy is, so the policy can be used to filter a query. Warnings and informational rules do not take part. |
| `Warn(ISpecification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds a rule that is reported when not met but does not make the object fail the policy. |
| `Warn(Expression<Func<T, bool>> predicate, string? message = default, string? code = default) : Policy<T>` | Adds a rule that is reported when not met but does not make the object fail the policy. |
| `Warn(Specification<T> specification, string? message = default, string? code = default) : Policy<T>` | Adds a rule that is reported when not met but does not make the object fail the policy. |
| `When(ISpecification<T> condition, Action<Policy<T>> rules) : Policy<T>` | Adds rules that only apply to objects satisfying `condition`. |
| `When(Expression<Func<T, bool>> condition, Action<Policy<T>> rules) : Policy<T>` | Adds rules that only apply to objects satisfying `condition`. |
| `When(Specification<T> condition, Action<Policy<T>> rules) : Policy<T>` | Adds rules that only apply to objects satisfying `condition`. |

### RuleSeverity

`enum RuleSeverity`

How serious it is when a policy rule is not met.

| Value | Description |
|---|---|
| `Error` | The object does not satisfy the policy. |
| `Warning` | Reported, but the object still satisfies the policy. |
| `Info` | Informational only. |

### SpecificationGuardExtensions

`static class SpecificationGuardExtensions`

Extension methods that enforce specifications as guard clauses.

| Member | Description |
|---|---|
| `EnsureSatisfiedBy<T>(this ISpecification<T> specification, T obj, string? message = default) : void` | Throws when `obj` does not satisfy the specification. The exception lists the conditions that failed and the values they saw. |

### SpecificationNotSatisfiedException

`class SpecificationNotSatisfiedException : Exception`

Thrown when an object is required to satisfy a specification and does not.

| Member | Description |
|---|---|
| `new SpecificationNotSatisfiedException(string message, IReadOnlyList<string>? reasons)` | Thrown when an object is required to satisfy a specification and does not. |
| `Reasons : IReadOnlyList<string>` | Gets one sentence per condition that caused the failure. |

## Properties

### CollectionPropertyExtensions

`static class CollectionPropertyExtensions`

Extensions for collection property specifications.

| Member | Description |
|---|---|
| `All<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property, Expression<Func<TElement, bool>> predicate) : ISpecification<T>` | Creates a specification where all elements in the collection satisfy the predicate. |
| `Any<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property, Expression<Func<TElement, bool>> predicate) : ISpecification<T>` | Creates a specification where any element in the collection satisfies the predicate. |
| `Contains<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property, TElement value) : ISpecification<T>` | Creates a specification where the collection contains the specified value. |
| `HasCount<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property, int count) : ISpecification<T>` | Creates a specification where the collection has the exact count. |
| `HasMaxCount<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property, int maxCount) : ISpecification<T>` | Creates a specification where the collection count is at most the specified value. |
| `HasMinCount<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property, int minCount) : ISpecification<T>` | Creates a specification where the collection count is at least the specified value. |
| `IsEmpty<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property) : ISpecification<T>` | Creates a specification where the collection is empty. |
| `IsNotEmpty<T, TElement>(this PropertySpecification<T, IEnumerable<TElement>> property) : ISpecification<T>` | Creates a specification where the collection is not empty. |

### ComparablePropertyExtensions

`static class ComparablePropertyExtensions`

Extensions for comparable property specifications.

| Member | Description |
|---|---|
| `GreaterThan<T, TProperty>(this PropertySpecification<T, TProperty> property, TProperty value) : ISpecification<T>` | Creates a specification where the property is greater than the specified value. |
| `GreaterThanOrEqual<T, TProperty>(this PropertySpecification<T, TProperty> property, TProperty value) : ISpecification<T>` | Creates a specification where the property is greater than or equal to the specified value. |
| `InRange<T, TProperty>(this PropertySpecification<T, TProperty> property, TProperty min, TProperty max) : ISpecification<T>` | Creates a specification where the property is within the specified range (inclusive). |
| `InRangeExclusive<T, TProperty>(this PropertySpecification<T, TProperty> property, TProperty min, TProperty max) : ISpecification<T>` | Creates a specification where the property is within the specified exclusive range. |
| `LessThan<T, TProperty>(this PropertySpecification<T, TProperty> property, TProperty value) : ISpecification<T>` | Creates a specification where the property is less than the specified value. |
| `LessThanOrEqual<T, TProperty>(this PropertySpecification<T, TProperty> property, TProperty value) : ISpecification<T>` | Creates a specification where the property is less than or equal to the specified value. |
| `OutsideRange<T, TProperty>(this PropertySpecification<T, TProperty> property, TProperty min, TProperty max) : ISpecification<T>` | Creates a specification where the property is outside the specified range. |

### PropertySpecification of T, TProperty

`class PropertySpecification<T, TProperty>`

Property-based specification with type-safe comparisons.

| Member | Description |
|---|---|
| `new PropertySpecification<T, TProperty>(Expression<Func<T, TProperty>> propertySelector)` | Creates the object. |
| `EqualTo(TProperty value) : ISpecification<T>` | Creates a specification where the property equals the specified value. |
| `In(params TProperty[] values) : ISpecification<T>` | Creates a specification where the property is in the specified collection. |
| `In(IEnumerable<TProperty> values) : ISpecification<T>` | Creates a specification where the property is in the specified collection. |
| `IsNotNull() : ISpecification<T>` | Creates a specification where the property is not null. |
| `IsNull() : ISpecification<T>` | Creates a specification where the property is null. |
| `Matches(Expression<Func<TProperty, bool>> predicate) : ISpecification<T>` | Creates a specification using a custom predicate on the property value. |
| `NotEqualTo(TProperty value) : ISpecification<T>` | Creates a specification where the property does not equal the specified value. |
| `NotIn(params TProperty[] values) : ISpecification<T>` | Creates a specification where the property is not in the specified collection. |
| `NotIn(IEnumerable<TProperty> values) : ISpecification<T>` | Creates a specification where the property is not in the specified collection. |

### Property of T

`static class Property<T>`

Entry point for property-based specifications with rich comparison operators.

| Member | Description |
|---|---|
| `For<TProperty>(Expression<Func<T, TProperty>> propertySelector) : PropertySpecification<T, TProperty>` | Creates a property specification builder for the specified property. |

### StringPropertyExtensions

`static class StringPropertyExtensions`

Extensions for string property specifications.

| Member | Description |
|---|---|
| `Contains<T>(this PropertySpecification<T, string> property, string value) : ISpecification<T>` | Creates a specification where the string contains the specified value. |
| `ContainsIgnoreCase<T>(this PropertySpecification<T, string> property, string value) : ISpecification<T>` | Creates a specification where the string contains the value (case-insensitive). |
| `EndsWith<T>(this PropertySpecification<T, string> property, string value) : ISpecification<T>` | Creates a specification where the string ends with the specified value. |
| `EqualsIgnoreCase<T>(this PropertySpecification<T, string> property, string value) : ISpecification<T>` | Creates a specification where the string equals the value (case-insensitive). |
| `HasContent<T>(this PropertySpecification<T, string> property) : ISpecification<T>` | Creates a specification where the string has content (not null or whitespace). |
| `HasLength<T>(this PropertySpecification<T, string> property, int length) : ISpecification<T>` | Creates a specification where the string length equals the specified value. |
| `HasLengthBetween<T>(this PropertySpecification<T, string> property, int min, int max) : ISpecification<T>` | Creates a specification where the string length is within the specified range. |
| `IsNotNullOrEmpty<T>(this PropertySpecification<T, string> property) : ISpecification<T>` | Creates a specification where the string is not null or empty. |
| `IsNullOrEmpty<T>(this PropertySpecification<T, string> property) : ISpecification<T>` | Creates a specification where the string is null or empty. |
| `IsNullOrWhiteSpace<T>(this PropertySpecification<T, string> property) : ISpecification<T>` | Creates a specification where the string is null or whitespace. |
| `StartsWith<T>(this PropertySpecification<T, string> property, string value) : ISpecification<T>` | Creates a specification where the string starts with the specified value. |

## Queries

### ExpressionInclude

`sealed class ExpressionInclude : IncludeDescriptor`

An include given as navigation expressions: the first selects a navigation of the queried type, and each one after it continues from the navigation before it.

| Member | Description |
|---|---|
| `Path : string` | Same as the member it overrides or implements. |
| `Steps : IReadOnlyList<LambdaExpression>` | Gets the navigation expressions in order: the include first, then each "then include". |

### IIncludableQuerySpecification of T, TProperty

`interface IIncludableQuerySpecification<T, TProperty>`

A query specification that has just been told to include a navigation, so that `ThenInclude` can continue from it.

| Member | Description |
|---|---|
| `Navigation : ExpressionInclude` | Gets the include that `ThenInclude` extends. |
| `Specification : QuerySpecification<T>` | Gets the query specification the include belongs to. |

### IQueryEvaluationStep

`interface IQueryEvaluationStep`

Applies one aspect of a `QuerySpecification` to a query. A `QueryEvaluator` is a list of these.

| Member | Description |
|---|---|
| `Phase : QueryEvaluationPhase` | Gets the stage this step belongs to, which decides when it runs. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Returns `source` with this step's part of the specification applied, or unchanged when the specification does not ask for it. |

### IncludableQuerySpecificationExtensions

`static class IncludableQuerySpecificationExtensions`

`ThenInclude` for query specifications.

| Member | Description |
|---|---|
| `ThenInclude<T, TPrevious, TProperty>(this IIncludableQuerySpecification<T, IEnumerable<TPrevious>> source, Expression<Func<TPrevious, TProperty>> navigation) : IncludableQuerySpecification<T, TProperty>` | Loads a navigation of each element of the collection that was included last. |
| `ThenInclude<T, TPrevious, TProperty>(this IIncludableQuerySpecification<T, TPrevious> source, Expression<Func<TPrevious, TProperty>> navigation) : IncludableQuerySpecification<T, TProperty>` | Loads a navigation of the reference that was included last. |

### IncludableQuerySpecification of T, TProperty

`sealed class IncludableQuerySpecification<T, TProperty> : QuerySpecification<T>, IIncludableQuerySpecification<T, TProperty>`

The result of `QuerySpecification.Include`. It is the same query specification, seen with the type of the navigation just included, so the chain can continue with `ThenInclude` or with any other query method.

### IncludeDescriptor

`abstract class IncludeDescriptor`

Related data that a `QuerySpecification` asks the provider to load with each item. It is either an `ExpressionInclude` or a `StringInclude`.

| Member | Description |
|---|---|
| `Path : string` | Gets the navigation path as dot-separated member names, for example `Orders.Items`. |

### KeysetPage

`struct KeysetPage : IEquatable<KeysetPage>`

A page chosen by position: the items that sort after a known key. The provider seeks straight to it, so the cost does not grow with how deep the page is.

| Member | Description |
|---|---|
| `new KeysetPage(object? After, int Size)` | A page chosen by position: the items that sort after a known key. The provider seeks straight to it, so the cost does not grow with how deep the page is. |
| `After : object?` | The sort key of the last item of the previous page, or null for the first page. When the sort key can be null (a nullable value type, or a reference type not declared non-nullable), null is a key like any other and the first page is a plain `Take`. |
| `Size : int` | The maximum number of items on the page. |

### LikePattern

`static class LikePattern`

SQL `LIKE` matching for in-memory evaluation, and helpers for building patterns safely.

| Member | Description |
|---|---|
| `EscapeCharacter : char` | The character that makes the wildcard after it literal. |
| `Contains(string term) : string` | Builds a pattern that matches values containing `term` literally. |
| `EndsWith(string term) : string` | Builds a pattern that matches values ending with `term` literally. |
| `Escape(string text) : string` | Escapes `%`, `_`, `[` and the escape character so that text supplied by a user is matched literally. `[` is escaped because SQL Server treats it as the start of a character class; a database that rejects an escape character before anything other than a wildcard will reject these patterns. |
| `IsMatch(string? input, string pattern) : bool` | Returns whether `input` matches `pattern`, ignoring case. A null input never matches. |
| `IsMatch(string? input, string pattern, bool ignoreCase) : bool` | Returns whether `input` matches `pattern`. A null input never matches. |
| `StartsWith(string term) : string` | Builds a pattern that matches values starting with `term` literally. |

### OffsetPage

`struct OffsetPage : IEquatable<OffsetPage>`

A page chosen by its number. The provider skips the pages before it.

| Member | Description |
|---|---|
| `new OffsetPage(int Number, int Size)` | A page chosen by its number. The provider skips the pages before it. |
| `Number : int` | The one-based page number. |
| `Size : int` | The maximum number of items on the page. |

### OrderStep

`sealed class OrderStep : IQueryEvaluationStep`

Applies the ordering of a query specification.

| Member | Description |
|---|---|
| `Instance : OrderStep` | Gets the shared instance. |
| `Phase : QueryEvaluationPhase` | Same as the member it overrides or implements. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Same as the member it overrides or implements. |

### PageRequest

`struct PageRequest`

Which page of a query is wanted: either an `OffsetPage` or a `KeysetPage`.

| Member | Description |
|---|---|
| `new PageRequest(OffsetPage value)` | Creates the object. |
| `new PageRequest(KeysetPage value)` | Creates the object. |
| `Value : object?` | The page that was given, as an object. |

### PagedResult of T

`sealed class PagedResult<T>`

One page of results together with the size of the whole result set.

| Member | Description |
|---|---|
| `new PagedResult<T>(IReadOnlyList<T> items, int totalCount, int pageNumber, int pageSize)` | One page of results together with the size of the whole result set. |
| `HasNextPage : bool` | Gets a value indicating whether a page follows this one. |
| `HasPreviousPage : bool` | Gets a value indicating whether a page precedes this one. |
| `Items : IReadOnlyList<T>` | Gets the items on this page. |
| `PageNumber : int` | Gets the one-based page number. |
| `PageSize : int` | Gets the maximum number of items per page. |
| `TotalCount : int` | Gets the number of items that match the criteria across all pages. |
| `TotalPages : int` | Gets the number of pages needed to hold every matching item. |
| `Map<TResult>(Func<T, TResult> selector) : PagedResult<TResult>` | Returns the same page with each item converted, for example from an entity to a view model. |

### PagingStep

`sealed class PagingStep : IQueryEvaluationStep`

Applies the keyset position, skip and take of a query specification.

| Member | Description |
|---|---|
| `Instance : PagingStep` | Gets the shared instance. |
| `Phase : QueryEvaluationPhase` | Same as the member it overrides or implements. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Same as the member it overrides or implements. |

### QueryEvaluationPhase

`enum QueryEvaluationPhase`

The stage of evaluation an `IQueryEvaluationStep` belongs to. Steps run in this order.

| Value | Description |
|---|---|
| `Criteria` | Decides which items match. These are the only steps that run for a count. |
| `Shaping` | Changes how the matching items are loaded or ordered, without changing which ones match. |
| `Paging` | Cuts the ordered result down to one page. |

### QueryEvaluator

`class QueryEvaluator`

Turns a `QuerySpecification` into a query by running a list of steps over a source.

| Member | Description |
|---|---|
| `new QueryEvaluator(params IEnumerable<IQueryEvaluationStep> steps)` | Creates an evaluator from the given steps. They run grouped by `IQueryEvaluationStep.Phase`, and in the order given within a phase. |
| `Default : QueryEvaluator` | Gets the evaluator with the standard steps only. |
| `Steps : IReadOnlyList<IQueryEvaluationStep>` | Gets the steps in the order they run. |
| `Evaluate<T, TResult>(IQueryable<T> source, QuerySpecification<T, TResult> specification) : IQueryable<TResult>` | Applies a projected query specification to a source. |
| `Evaluate<T>(IQueryable<T> source, QuerySpecification<T> specification, bool criteriaOnly = false) : IQueryable<T>` | Applies a query specification to a source. |
| `Replace<TStep>(IQueryEvaluationStep replacement) : QueryEvaluator` | Returns a new evaluator in which every step of type `TStep` is replaced. |
| `With(params IEnumerable<IQueryEvaluationStep> steps) : QueryEvaluator` | Returns a new evaluator that also runs the given steps. |

### QuerySpecificationExtensions

`static class QuerySpecificationExtensions`

Extension members for applying query specifications.

| Member | Description |
|---|---|
| `Apply<T>(this IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Applies a query specification's filter, searches, ordering and paging to this query. |
| `Apply<T, TResult>(this IQueryable<T> source, QuerySpecification<T, TResult> specification) : IQueryable<TResult>` | Applies a query specification's filter, searches, ordering, paging and projection to this query. |
| `get_Item<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Gets this query with a query specification applied: `customers[activeFirstPage]`. |

### QuerySpecification of T

`class QuerySpecification<T>`

A complete, reusable query shape: which items to return, what to search for, what related data to load, in what order, and which page. It applies to any `IQueryable`, so the provider performs the work, and to in-memory sequences.

| Member | Description |
|---|---|
| `CacheDuration : TimeSpan?` | Gets how long cached results stay valid, if a duration was given. |
| `CacheEnabled : bool` | Gets a value indicating whether the results may be cached. |
| `CacheKey : string?` | Gets the key under which the results may be cached, or null when caching was not requested. |
| `Criteria : ISpecification<T>` | Gets the filter. When no filter was added, every item matches. |
| `IgnoresAutoIncludes : bool` | Gets a value indicating whether navigations configured to load automatically are left out. |
| `IgnoresQueryFilters : bool` | Gets a value indicating whether the provider's global query filters are bypassed. |
| `Includes : IReadOnlyList<IncludeDescriptor>` | Gets the related data to load with each item. Providers that do not load related data ignore it. |
| `IsSplitQuery : bool` | Gets a value indicating whether included collections should be loaded with separate queries. |
| `Items : IDictionary<string, object?>` | Gets a bag of named values for custom builder methods and custom evaluation steps. |
| `Orderings : IReadOnlyList<SortDescriptor>` | Gets the sort keys in order of precedence. |
| `PostProcessor : Func<IEnumerable<T>, IEnumerable<T>>?` | Gets the function applied to the results after the query has run, if any. |
| `protected Query : QuerySpecification<T>` | Gets this specification, so that a derived class can write `Query.Where(...)` in its constructor. |
| `Searches : IReadOnlyList<SearchCriterion<T>>` | Gets the `LIKE` searches. Searches in the same group are alternatives; every group must match. |
| `SeekPredicate : Expression<Func<T, bool>>?` | Gets the keyset filter set by `QuerySpecification.SeekAfter`, if any. |
| `SkipCount : int?` | Gets the number of items to skip, if set. |
| `Tags : IReadOnlyList<string>` | Gets the tags attached to the query, in the order they were added. |
| `TakeCount : int?` | Gets the maximum number of items to return, if set. |
| `Tracking : QueryTracking` | Gets how a tracking provider should treat the results. |
| `Apply(IQueryable<T> source) : IQueryable<T>` | Applies the whole query to a provider-backed source. |
| `Apply(IEnumerable<T> source) : IEnumerable<T>` | Applies the whole query to an in-memory sequence. |
| `ApplyCriteria(IQueryable<T> source) : IQueryable<T>` | Applies only the filter and the searches, which is what a total count needs. |
| `AsNoTracking(bool condition = true) : QuerySpecification<T>` | Asks a tracking provider not to track the results. |
| `AsNoTrackingWithIdentityResolution(bool condition = true) : QuerySpecification<T>` | Asks a tracking provider not to track the results, while still returning one instance per entity. |
| `AsSplitQuery(bool condition = true) : QuerySpecification<T>` | Asks the provider to load included collections with separate queries instead of one large join. |
| `AsTracking(bool condition = true) : QuerySpecification<T>` | Asks a tracking provider to track the results, even when its default is not to. |
| `CacheFor(TimeSpan duration) : QuerySpecification<T>` | States how long cached results stay valid. |
| `Clone() : QuerySpecification<T>` | Returns an independent copy: changing either specification afterwards does not affect the other. |
| `Describe() : string` | Describes the query in words, for logs and diagnostics. |
| `EnableCache(string name, params ReadOnlySpan<object?> arguments) : QuerySpecification<T>` | Allows the results to be cached under a key made of a name and the values that distinguish this query from others of the same kind, joined with dashes. |
| `Evaluate(IEnumerable<T> source) : IEnumerable<T>` | Applies the whole query to an in-memory sequence: filter, searches, ordering, paging and post-processing. Options that only mean something to a provider are ignored. |
| `IgnoreAutoIncludes(bool condition = true) : QuerySpecification<T>` | Leaves out the navigations that the model loads automatically. |
| `IgnoreQueryFilters(bool condition = true) : QuerySpecification<T>` | Bypasses the provider's global query filters, such as soft-delete or tenant filters. |
| `Include<TProperty>(Expression<Func<T, TProperty>> navigation, bool condition = true) : IncludableQuerySpecification<T, TProperty>` | Loads a navigation with each item. Continue with `ThenInclude` to load what hangs off it. |
| `Include(string navigationPath, bool condition = true) : QuerySpecification<T>` | Loads a navigation given as a dot-separated path, for example `"Orders.Items"`. |
| `IsSatisfiedBy(T item) : bool` | Returns whether one item passes the filter and the searches. Ordering and paging do not apply to a single item. |
| `OrderBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T>` | Sorts ascending by the given key, replacing any earlier ordering. |
| `OrderBy(string ordering, params ReadOnlySpan<string> allowedFields) : QuerySpecification<T>` | Sorts by member names given as text, for example `"Name desc, Address.City"`, replacing any earlier ordering. Names are matched without regard to case. |
| `OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T>` | Sorts descending by the given key, replacing any earlier ordering. |
| `Page(PageRequest request) : QuerySpecification<T>` | Selects a page given as either an `OffsetPage` or a `KeysetPage`, so that a caller can choose the style of paging. A keyset page needs the query to be ordered by exactly one key first. |
| `Page(int pageNumber, int pageSize) : QuerySpecification<T>` | Selects one page. Page numbers start at 1. |
| `PostProcess(Func<IEnumerable<T>, IEnumerable<T>> processor) : QuerySpecification<T>` | Registers a function that runs over the results in memory after the query has executed. |
| `Search(Expression<Func<T, string?>> selector, string pattern, int group = 1, bool condition = true) : QuerySpecification<T>` | Adds a `LIKE` search. The pattern is used as written, so include the wildcards: `"%smith%"` for contains, `"smith%"` for starts with. Searches that share a `group` are alternatives (OR); every group must match (AND). |
| `SearchFor(string? term, params ReadOnlySpan<Expression<Func<T, string?>>> fields) : QuerySpecification<T>` | Searches several members for a piece of text: an item matches when any of them contains it. Wildcards in the text are matched literally. A null or blank term adds nothing, so the value of an optional search box can be passed straight in. |
| `SeekAfter<TKey>(TKey lastKey) : QuerySpecification<T>` | Keyset paging: returns only the items that sort after `lastKey`, the sort key of the last item of the previous page. Unlike `QuerySpecification.Skip`, the provider does not have to read and discard the earlier pages. |
| `Select<TResult>(Expression<Func<T, TResult>> selector) : QuerySpecification<T, TResult>` | Adds a projection, producing a query specification that returns `TResult`. The projected specification shares this one's filter, ordering and paging, and the chain can continue from it. |
| `SelectMany<TResult>(Expression<Func<T, IEnumerable<TResult>>> selector) : QuerySpecification<T, TResult>` | Adds a projection that flattens a collection of each item, producing a query specification that returns `TResult`. Paging then counts the flattened results. |
| `Skip(int count, bool condition = true) : QuerySpecification<T>` | Skips the given number of items. |
| `TagWith(string tag, bool condition = true) : QuerySpecification<T>` | Attaches a tag that the provider writes into the generated command, which makes the query easy to find in logs. Several tags are kept in the order they were added. |
| `Take(int count, bool condition = true) : QuerySpecification<T>` | Returns at most the given number of items. |
| `ThenBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T>` | Adds an ascending sort key that breaks ties left by the earlier keys. |
| `ThenByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T>` | Adds a descending sort key that breaks ties left by the earlier keys. |
| `ToPagedResult(IQueryable<T> source) : PagedResult<T>` | Runs the query and a count of all matching items, and returns both as one page. |
| `ToPagedResult(IEnumerable<T> source) : PagedResult<T>` | Evaluates the query over an in-memory sequence and returns one page with the total number of matching items. |
| `ToSpecification() : ISpecification<T>` | Returns the filter and the searches as one specification, for use wherever a plain specification is expected. |
| `Where(ISpecification<T> specification, bool condition = true) : QuerySpecification<T>` | Adds a filter. Several filters are combined with AND. |
| `Where(Expression<Func<T, bool>> predicate, bool condition = true) : QuerySpecification<T>` | Adds a filter. Several filters are combined with AND. |
| `Where(Specification<T> specification, bool condition = true) : QuerySpecification<T>` | Adds a filter. Several filters are combined with AND. |
| `WithCacheKey(string cacheKey, bool condition = true) : QuerySpecification<T>` | Allows the results to be cached under the given key. |
| `WithProjectionOf<TResult>(QuerySpecification<T, TResult> projection) : QuerySpecification<T, TResult>` | Combines this specification's filter, ordering and paging with the projection of another one. Neither input is changed. |

### QuerySpecification of T, TResult

`class QuerySpecification<T, TResult> : QuerySpecification<T>`

A `QuerySpecification` whose results are projected to `TResult`.

| Member | Description |
|---|---|
| `ManySelector : Expression<Func<T, IEnumerable<TResult>>>?` | Gets the flattening projection, when the specification was built with `SelectMany`. |
| `ResultPostProcessor : Func<IEnumerable<TResult>, IEnumerable<TResult>>?` | Gets the function applied to the projected results after the query has run, if any. |
| `Selector : Expression<Func<T, TResult>>?` | Gets the projection applied to each item, when the specification was built with `Select`. |
| `Apply(IQueryable<T> source) : IQueryable<TResult>` | Applies the filter, ordering, paging and projection to a provider-backed source. |
| `Apply(IEnumerable<T> source) : IEnumerable<TResult>` | Applies the filter, ordering, paging and projection to an in-memory sequence. |
| `AsNoTracking(bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `AsNoTrackingWithIdentityResolution(bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `AsSplitQuery(bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `AsTracking(bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `CacheFor(TimeSpan duration) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Clone() : QuerySpecification<T, TResult>` | Returns an independent copy, including the projection. |
| `EnableCache(string name, params ReadOnlySpan<object?> arguments) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Evaluate(IEnumerable<T> source) : IEnumerable<TResult>` | Applies the whole query, including the projection and post-processing, to an in-memory sequence. |
| `IgnoreAutoIncludes(bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `IgnoreQueryFilters(bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Include(string navigationPath, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `OrderBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `OrderBy(string ordering, params ReadOnlySpan<string> allowedFields) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `OrderByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Page(PageRequest request) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Page(int pageNumber, int pageSize) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `PostProcess(Func<IEnumerable<T>, IEnumerable<T>> processor) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `PostProcessResults(Func<IEnumerable<TResult>, IEnumerable<TResult>> processor) : QuerySpecification<T, TResult>` | Registers a function that runs over the projected results in memory after the query has executed. |
| `Search(Expression<Func<T, string?>> selector, string pattern, int group = 1, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `SearchFor(string? term, params ReadOnlySpan<Expression<Func<T, string?>>> fields) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `SeekAfter<TKey>(TKey lastKey) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Select(Expression<Func<T, TResult>> selector) : QuerySpecification<T, TResult>` | Sets the projection applied to each item. |
| `SelectMany(Expression<Func<T, IEnumerable<TResult>>> selector) : QuerySpecification<T, TResult>` | Sets a projection that flattens a collection of each item. |
| `Skip(int count, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `TagWith(string tag, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Take(int count, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `ThenBy<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `ThenByDescending<TKey>(Expression<Func<T, TKey>> keySelector, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `ToPagedResult(IQueryable<T> source) : PagedResult<TResult>` | Runs the projected query and a count of all matching results, and returns both as one page. |
| `Where(ISpecification<T> specification, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Where(Expression<Func<T, bool>> predicate, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `Where(Specification<T> specification, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |
| `WithCacheKey(string cacheKey, bool condition = true) : QuerySpecification<T, TResult>` | Same as the member it overrides or implements. |

### QueryTracking

`enum QueryTracking`

How a provider that tracks entities should treat the results of a `QuerySpecification`.

| Value | Description |
|---|---|
| `Default` | Use whatever the provider or its context is configured to do. |
| `Tracking` | Track the returned entities for changes. |
| `NoTracking` | Do not track the returned entities. |
| `NoTrackingWithIdentityResolution` | Do not track, but return one instance per entity even when it appears several times. |

### SearchCriterion of T

`sealed class SearchCriterion<T>`

One `LIKE` search of a `QuerySpecification`: a text member and the pattern it must match.

| Member | Description |
|---|---|
| `Group : int` | Gets the group. Searches in the same group are alternatives; every group must match. |
| `Pattern : string` | Gets the `LIKE` pattern. See `LikePattern` for the wildcards. |
| `Selector : Expression<Func<T, string?>>` | Gets the expression that selects the text to search. |
| `IsMatch(T item) : bool` | Returns whether the selected text of `item` matches the pattern. |

### SearchStep

`class SearchStep : IQueryEvaluationStep`

Applies the `LIKE` searches of a query specification.

| Member | Description |
|---|---|
| `Instance : SearchStep` | Gets the shared in-memory instance. |
| `Phase : QueryEvaluationPhase` | Same as the member it overrides or implements. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Same as the member it overrides or implements. |
| `BuildPredicate<T>(IReadOnlyList<SearchCriterion<T>> searches) : Expression<Func<T, bool>>?` | Combines searches into one predicate: alternatives within a group, every group required. Returns null when there is nothing to search for. |
| `protected CreateLike(Expression text, Expression pattern) : Expression` | Builds the expression that tests `text` against `pattern`. The pattern uses `LikePattern.EscapeCharacter` as its escape character. |

### SortDescriptor

`sealed class SortDescriptor`

Describes one sort key of a `QuerySpecification`.

| Member | Description |
|---|---|
| `Descending : bool` | Gets a value indicating whether the sort is descending. |
| `KeySelector : LambdaExpression` | Gets the expression that selects the sort key. |

### StringInclude

`sealed class StringInclude : IncludeDescriptor`

An include given as a dot-separated navigation path, for example `Orders.Items`.

| Member | Description |
|---|---|
| `Path : string` | Same as the member it overrides or implements. |

### WhereStep

`sealed class WhereStep : IQueryEvaluationStep`

Applies the filter of a query specification.

| Member | Description |
|---|---|
| `Instance : WhereStep` | Gets the shared instance. |
| `Phase : QueryEvaluationPhase` | Same as the member it overrides or implements. |
| `Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) : IQueryable<T>` | Same as the member it overrides or implements. |

## Repositories

### IEntityCounter of T

`interface IEntityCounter<T>`

Counts entities, or tells whether there are any, without loading them. Ask for it instead of `IReadRepository` in code that needs nothing else.

| Member | Description |
|---|---|
| `AnyAsync(CancellationToken cancellationToken = default) : Task<bool>` | Returns whether there is any entity. |
| `AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<bool>` | Returns whether any entity matches the specification. Ordering and paging are ignored. |
| `CountAsync(CancellationToken cancellationToken = default) : Task<int>` | Counts every entity. |
| `CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Counts the entities that match the specification. Ordering and paging are ignored. |

### IEntityFinder of T

`interface IEntityFinder<T>`

Finds one entity, by its key or through a query specification. Ask for it instead of `IReadRepository` in code that needs nothing else.

| Member | Description |
|---|---|
| `FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Returns the first entity the specification selects, or null when it selects none. |
| `FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Returns the first result the specification selects, or the default value when it selects none. |
| `GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) : Task<T>` | Returns the entity with the given key, or null when there is none. |
| `SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Returns the only entity the specification selects, or null when it selects none. |
| `SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Returns the only result the specification selects, or the default value when it selects none. |

### IEntityLister of T

`interface IEntityLister<T>`

Lists entities through query specifications: all of them, a page at a time or as a stream. Ask for it instead of `IReadRepository` in code that needs nothing else.

| Member | Description |
|---|---|
| `AsAsyncEnumerable(QuerySpecification<T> specification) : IAsyncEnumerable<T>` | Streams the entities the specification selects, without holding them all in memory. |
| `ListAsync(CancellationToken cancellationToken = default) : Task<List<T>>` | Returns every entity. |
| `ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<List<T>>` | Returns the entities the specification selects. |
| `ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<List<TResult>>` | Returns the results the specification selects. |
| `PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<PagedResult<T>>` | Returns the page the specification selects together with the number of entities that match across all pages. |
| `PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<PagedResult<TResult>>` | Returns the page of results the specification selects together with the total across all pages. |

### IReadRepository of T

`interface IReadRepository<T> : IEntityFinder<T>, IEntityLister<T>, IEntityCounter<T>`

Reads entities through query specifications. The data store behind it is whatever the implementation chooses; `InMemoryRepository` keeps them in a list, and the Entity Framework Core package provides one over a `DbContext`.

### IRepository of T

`interface IRepository<T> : IReadRepository<T>, IWriteRepository<T>`

Reads and changes entities. Each change is saved before the method returns.

### IWriteRepository of T

`interface IWriteRepository<T>`

Adds, changes and removes entities, and cannot be asked to read them. Each change is saved before the method returns.

| Member | Description |
|---|---|
| `AddAsync(T entity, CancellationToken cancellationToken = default) : Task<T>` | Adds an entity and returns it. |
| `AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<IReadOnlyList<T>>` | Adds several entities and returns them. |
| `DeleteAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Removes an entity and returns the number of records written. |
| `DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Removes several entities and returns the number of records written. |
| `DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Removes every entity that matches the specification and returns how many were removed. Ordering and paging are ignored. |
| `SaveChangesAsync(CancellationToken cancellationToken = default) : Task<int>` | Saves changes made outside the other methods and returns the number of records written. |
| `UpdateAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Saves the changes made to an entity and returns the number of records written. |
| `UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Saves the changes made to several entities and returns the number of records written. |

### InMemoryRepository of T

`class InMemoryRepository<T> : IRepository<T>`

A repository that keeps its entities in memory. It evaluates query specifications exactly as `QuerySpecification.Evaluate` does, which makes it a faithful stand-in for a database-backed repository in tests, and a simple store for small sets of data.

| Member | Description |
|---|---|
| `new InMemoryRepository<T>(IEnumerable<T>? entities = default, Func<T, object?>? keySelector = default)` | Creates a repository, optionally seeded with entities. |
| `AddAsync(T entity, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `AddRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<IReadOnlyList<T>>` | Same as the member it overrides or implements. |
| `AnyAsync(CancellationToken cancellationToken = default) : Task<bool>` | Same as the member it overrides or implements. |
| `AnyAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<bool>` | Same as the member it overrides or implements. |
| `AsAsyncEnumerable(QuerySpecification<T> specification) : IAsyncEnumerable<T>` | Same as the member it overrides or implements. |
| `CountAsync(CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `CountAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `DeleteRangeAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Same as the member it overrides or implements. |
| `FirstOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `FirstOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Same as the member it overrides or implements. |
| `GetByIdAsync<TId>(TId id, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `ListAsync(CancellationToken cancellationToken = default) : Task<List<T>>` | Same as the member it overrides or implements. |
| `ListAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<List<T>>` | Same as the member it overrides or implements. |
| `ListAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<List<TResult>>` | Same as the member it overrides or implements. |
| `PageAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<PagedResult<T>>` | Same as the member it overrides or implements. |
| `PageAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<PagedResult<TResult>>` | Same as the member it overrides or implements. |
| `SaveChangesAsync(CancellationToken cancellationToken = default) : Task<int>` | Nothing is pending in memory, so this always reports zero. |
| `SingleOrDefaultAsync(QuerySpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Same as the member it overrides or implements. |
| `SingleOrDefaultAsync<TResult>(QuerySpecification<T, TResult> specification, CancellationToken cancellationToken = default) : Task<TResult>` | Same as the member it overrides or implements. |
| `UpdateAsync(T entity, CancellationToken cancellationToken = default) : Task<int>` | Entities are held by reference, so a change to one is already visible; this reports whether the entity is in the repository. |
| `UpdateRangeAsync(IEnumerable<T> entities, CancellationToken cancellationToken = default) : Task<int>` | Entities are held by reference, so a change to one is already visible; this reports whether the entity is in the repository. |

### ReadRepositoryExtensions

`static class ReadRepositoryExtensions`

Lets a repository be queried with a plain specification, without wrapping it in a query specification first.

| Member | Description |
|---|---|
| `AnyAsync<T>(this IEntityCounter<T> repository, ISpecification<T> specification, CancellationToken cancellationToken = default) : Task<bool>` | Returns whether any entity satisfies the specification. |
| `CountAsync<T>(this IEntityCounter<T> repository, ISpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Counts the entities that satisfy the specification. |
| `DeleteRangeAsync<T>(this IWriteRepository<T> repository, ISpecification<T> specification, CancellationToken cancellationToken = default) : Task<int>` | Removes every entity that satisfies the specification and returns how many were removed. |
| `FirstOrDefaultAsync<T>(this IEntityFinder<T> repository, ISpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Returns the first entity that satisfies the specification, or null when none does. |
| `ListAsync<T>(this IEntityLister<T> repository, ISpecification<T> specification, CancellationToken cancellationToken = default) : Task<List<T>>` | Returns the entities that satisfy the specification. |
| `SingleOrDefaultAsync<T>(this IEntityFinder<T> repository, ISpecification<T> specification, CancellationToken cancellationToken = default) : Task<T>` | Returns the only entity that satisfies the specification, or null when none does. |

## Scoring

### ScoreContribution

`sealed class ScoreContribution`

The contribution of one criterion to the score of a particular object.

| Member | Description |
|---|---|
| `IsSatisfied : bool` | Gets a value indicating whether the object satisfied the criterion. |
| `Name : string` | Gets the name of the criterion. |
| `Points : double` | Gets the points this criterion added to the score: its weight when satisfied, otherwise zero. |
| `Weight : double` | Gets the weight of the criterion. |

### ScoreCriterion of T

`sealed class ScoreCriterion<T>`

One weighted criterion of a `Scorecard`.

| Member | Description |
|---|---|
| `Name : string` | Gets the name of the criterion. |
| `Specification : ISpecification<T>` | Gets the specification that earns the weight when satisfied. |
| `Weight : double` | Gets the points added to the score when the specification is satisfied. May be negative. |

### ScoreResult

`sealed class ScoreResult`

The score of one object, broken down by criterion.

| Member | Description |
|---|---|
| `Contributions : IReadOnlyList<ScoreContribution>` | Gets what each criterion contributed. |
| `MaxScore : double` | Gets the highest score any object could reach. |
| `Ratio : double` | Gets the score as a fraction of `ScoreResult.MaxScore`; zero when no criterion has a positive weight. |
| `Score : double` | Gets the total score. |

### Scorecard

`static class Scorecard`

Entry point for building scorecards.

| Member | Description |
|---|---|
| `For<T>() : Scorecard<T>` | Starts a scorecard for `T`. |

### Scorecard of T

`sealed class Scorecard<T>`

Scores objects by how many weighted specifications they satisfy, for ranking and for "matches enough of these" rules. The score is available as an expression, so a database can order and filter by it.

| Member | Description |
|---|---|
| `Criteria : IReadOnlyList<ScoreCriterion<T>>` | Gets the criteria in the order they were added. |
| `MaxScore : double` | Gets the highest reachable score: the sum of all positive weights. |
| `Add(ISpecification<T> specification, double weight, string? name = default) : Scorecard<T>` | Adds a criterion worth `weight` points when satisfied. Use a negative weight for a penalty. |
| `Add(Expression<Func<T, bool>> predicate, double weight, string? name = default) : Scorecard<T>` | Adds a criterion worth `weight` points when satisfied. Use a negative weight for a penalty. |
| `Add(Specification<T> specification, double weight, string? name = default) : Scorecard<T>` | Adds a criterion worth `weight` points when satisfied. Use a negative weight for a penalty. |
| `AtLeast(double threshold) : ISpecification<T>` | Returns a specification satisfied by objects scoring at least `threshold`. |
| `Evaluate(T obj) : ScoreResult` | Computes the score of an object and reports what each criterion contributed. |
| `Rank(IQueryable<T> source) : IOrderedQueryable<T>` | Orders a query by score, best first. |
| `Rank(IEnumerable<T> source) : IReadOnlyList<ValueTuple<T, double>>` | Scores every item of a sequence and returns them best first. Items with equal scores keep their original order. |
| `Score(T obj) : double` | Computes the score of an object. |
| `ToExpression() : Expression<Func<T, double>>` | Returns the score as an expression: the sum of each weight whose specification is satisfied. It can be passed to `OrderByDescending` or `Select` on a query. |

## Specifications

### AndNotSpecification of T

`class AndNotSpecification<T> : CompositeSpecification<T>`

Represents the combined specification which indicates that the first specification can be satisifed by the given object whereas the second one cannot.

| Member | Description |
|---|---|
| `new AndNotSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Constructs a new instance of `AndNotSpecification` class. |

### AndSpecification of T

`class AndSpecification<T> : CompositeSpecification<T>`

Represents the combined specification which indicates that both of the given specifications should be satisfied by the given object.

| Member | Description |
|---|---|
| `new AndSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Constructs a new instance of `AndSpecification` class. |

### AnySpecification of T

`sealed class AnySpecification<T> : Specification<T>`

Represents the specification that can be satisfied by the given object in any circumstance.

### CompositeSpecification of T

`abstract class CompositeSpecification<T> : Specification<T>, ICompositeSpecification<T>`

Represents the base class for composite specifications.

| Member | Description |
|---|---|
| `Left : ISpecification<T>` | Gets the first specification. |
| `Right : ISpecification<T>` | Gets the second specification. |

### ExpressionFuncExtender

`static class ExpressionFuncExtender`

Represents the extender for Expression[Func[T, bool]] type. This is part of the solution which solves the expression parameter problem when going to Entity Framework. For more information about this solution please refer to http://blogs.msdn.com/b/meek/archive/2008/05/02/linq-to-entities-combining-predicates.aspx.

| Member | Description |
|---|---|
| `And<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second) : Expression<Func<T, bool>>` | Combines two given expressions by using the AND semantics. |
| `Or<T>(this Expression<Func<T, bool>> first, Expression<Func<T, bool>> second) : Expression<Func<T, bool>>` | Combines two given expressions by using the OR semantics. |

### ExpressionSpecification of T

`class ExpressionSpecification<T> : Specification<T>`

Represents the specification which is represented by the corresponding LINQ expression.

| Member | Description |
|---|---|
| `new ExpressionSpecification<T>(Expression<Func<T, bool>> expression)` | Initializes a new instance of `ExpressionSpecification<T>` class. |

### ICompositeSpecification of T

`interface ICompositeSpecification<T> : ISpecification<T>`

Represents that the implemented classes are composite specifications.

| Member | Description |
|---|---|
| `Left : ISpecification<T>` | Gets the left side of the specification. |
| `Right : ISpecification<T>` | Gets the right side of the specification. |

### ISpecificationParser of TCriteria

`interface ISpecificationParser<TCriteria>`

Represents that the implemented classes are specification parsers that parses the given specification to a domain specific criteria object, such as the `ICriteria` instance in NHibernate.

| Member | Description |
|---|---|
| `Parse<T>(ISpecification<T> specification) : TCriteria` | Parses the given specification to a domain specific criteria object. |

### ISpecification of T

`interface ISpecification<T>`

Represents that the implemented classes are specifications. For more information about the specification pattern, please refer to http://martinfowler.com/apsupp/spec.pdf.

| Member | Description |
|---|---|
| `IsSatisfiedBy(T obj) : bool` | Returns a `Boolean` value which indicates whether the specification is satisfied by the given object. |
| `ToExpression() : Expression<Func<T, bool>>` | Gets the LINQ expression which represents the current specification. |

### IffSpecification of T

`class IffSpecification<T> : CompositeSpecification<T>`

Represents bi-conditional (A if and only if B). Both must be true or both must be false.

| Member | Description |
|---|---|
| `new IffSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Represents bi-conditional (A if and only if B). Both must be true or both must be false. |

### ImpliesSpecification of T

`class ImpliesSpecification<T> : CompositeSpecification<T>`

Represents logical implication (A implies B = !A || B). If A is true, then B must be true. If A is false, result is true regardless of B.

| Member | Description |
|---|---|
| `new ImpliesSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Represents logical implication (A implies B = !A \|\| B). If A is true, then B must be true. If A is false, result is true regardless of B. |

### NandSpecification of T

`class NandSpecification<T> : CompositeSpecification<T>`

Represents NAND (NOT AND) - false only when both are true.

| Member | Description |
|---|---|
| `new NandSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Represents NAND (NOT AND) - false only when both are true. |

### NoneSpecification of T

`sealed class NoneSpecification<T> : Specification<T>`

Represents the specification that can be satisfied by the given object in no circumstance.

### NorSpecification of T

`class NorSpecification<T> : CompositeSpecification<T>`

Represents NOR (NOT OR) - true only when both are false.

| Member | Description |
|---|---|
| `new NorSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Represents NOR (NOT OR) - true only when both are false. |

### NotSpecification of T

`class NotSpecification<T> : Specification<T>`

Represents the specification which indicates the semantics opposite to the given specification.

| Member | Description |
|---|---|
| `new NotSpecification<T>(ISpecification<T> specification)` | Initializes a new instance of `NotSpecification` class. |
| `Inner : ISpecification<T>` | Gets the specification being negated. |

### OrSpecification of T

`class OrSpecification<T> : CompositeSpecification<T>`

Represents the combined specification which indicates that either of the given specification should be satisfied by the given object.

| Member | Description |
|---|---|
| `new OrSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Initializes a new instance of `OrSpecification` class. |

### SpecificationExtensions

`static class SpecificationExtensions`

Combines specifications with logical operators: `And`, `Or`, `Not`, `Xor` and the rest.

| Member | Description |
|---|---|
| `And<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Combines the current specification instance with another specification instance and returns the combined specification which represents that both the current and the given specification must be satisfied by the given object. |
| `AndNot<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Combines the current specification instance with another specification instance and returns the combined specification which represents that the current specification should be satisfied by the given object but the specified specification should not. |
| `Iff<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Creates a bi-conditional (A if and only if B). Both specifications must have the same result (both true or both false). |
| `Implies<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Creates a logical implication (A implies B). If the current specification is satisfied, the other must also be satisfied. |
| `Nand<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Creates a NAND specification (NOT AND). Returns false only when both specifications are satisfied. |
| `Nor<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Creates a NOR specification (NOT OR). Returns true only when both specifications are not satisfied. |
| `Not<T>(this ISpecification<T> specification) : ISpecification<T>` | Reverses the current specification instance and returns a specification which represents the semantics opposite to the current specification. |
| `Or<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Combines the current specification instance with another specification instance and returns the combined specification which represents that either the current or the given specification should be satisfied by the given object. |
| `Xor<T>(this ISpecification<T> specification, ISpecification<T> other) : ISpecification<T>` | Combines two specifications with XOR (exclusive OR). Exactly one of the specifications must be satisfied. |

### SpecificationOperators

`static class SpecificationOperators`

The `&`, `|`, `^` and `!` operators for values typed as `ISpecification`.

| Member | Description |
|---|---|
| `operator &<T>(ISpecification<T> left, ISpecification<T> right) : ISpecification<T>` | Both specifications must be satisfied. |
| `operator \|<T>(ISpecification<T> left, ISpecification<T> right) : ISpecification<T>` | At least one of the specifications must be satisfied. |
| `operator ^<T>(ISpecification<T> left, ISpecification<T> right) : ISpecification<T>` | Exactly one of the specifications must be satisfied. |
| `operator !<T>(ISpecification<T> specification) : ISpecification<T>` | The specification must not be satisfied. |

### Specification of T

`abstract class Specification<T> : ISpecification<T>`

Represents the base class for specifications.

| Member | Description |
|---|---|
| `IsSatisfiedBy(T obj) : bool` | Returns a `Boolean` value which indicates whether the specification is satisfied by the given object. |
| `ToExpression() : Expression<Func<T, bool>>` | Gets the LINQ expression which represents the current specification. |
| `operator &(Specification<T> left, Specification<T> right) : Specification<T>` | Combines two specifications so that both must be satisfied. |
| `operator &(Specification<T> left, ISpecification<T> right) : Specification<T>` | Combines two specifications so that both must be satisfied. |
| `operator &(ISpecification<T> left, Specification<T> right) : Specification<T>` | Combines two specifications so that both must be satisfied. |
| `operator \|(Specification<T> left, Specification<T> right) : Specification<T>` | Combines two specifications so that at least one must be satisfied. |
| `operator \|(Specification<T> left, ISpecification<T> right) : Specification<T>` | Combines two specifications so that at least one must be satisfied. |
| `operator \|(ISpecification<T> left, Specification<T> right) : Specification<T>` | Combines two specifications so that at least one must be satisfied. |
| `operator ^(Specification<T> left, Specification<T> right) : Specification<T>` | Combines two specifications so that exactly one must be satisfied. |
| `operator ^(Specification<T> left, ISpecification<T> right) : Specification<T>` | Combines two specifications so that exactly one must be satisfied. |
| `operator ^(ISpecification<T> left, Specification<T> right) : Specification<T>` | Combines two specifications so that exactly one must be satisfied. |
| `implicit operator(Specification<T> specification) : Expression<Func<T, bool>>` | Implicitly converts a specification to expression. |
| `operator !(Specification<T> specification) : Specification<T>` | Negates a specification. |

### XorSpecification of T

`class XorSpecification<T> : CompositeSpecification<T>`

Represents exclusive OR - exactly one of the specifications must be satisfied.

| Member | Description |
|---|---|
| `new XorSpecification<T>(ISpecification<T> left, ISpecification<T> right)` | Represents exclusive OR - exactly one of the specifications must be satisfied. |

## Temporal

### DateOnlySpecification of T

`class DateOnlySpecification<T>`

Specification builder for `DateOnly` properties.

| Member | Description |
|---|---|
| `new DateOnlySpecification<T>(Expression<Func<T, DateOnly>> propertySelector)` | Creates the object. |
| `new DateOnlySpecification<T>(Expression<Func<T, DateOnly>> propertySelector, TimeProvider? timeProvider)` | Initializes a new instance that reads the current date from `timeProvider`, or from the system clock when it is `null`. |
| `After(DateOnly date) : ISpecification<T>` | Creates a specification where the date is after the specified date. |
| `Before(DateOnly date) : ISpecification<T>` | Creates a specification where the date is before the specified date. |
| `Between(DateOnly start, DateOnly end) : ISpecification<T>` | Creates a specification where the date is between two dates (inclusive). |
| `InMonth(int year, int month) : ISpecification<T>` | Creates a specification where the date is in the specified month of the specified year. |
| `InTheFuture() : ISpecification<T>` | Creates a specification where the date is after the current local date. |
| `InThePast() : ISpecification<T>` | Creates a specification where the date is before the current local date. |
| `InYear(int year) : ISpecification<T>` | Creates a specification where the date is in the specified year. |
| `On(DateOnly date) : ISpecification<T>` | Creates a specification where the date is exactly the specified date. |
| `OnDayOfWeek(DayOfWeek dayOfWeek) : ISpecification<T>` | Creates a specification where the date is on the specified day of the week. |
| `OnOrAfter(DateOnly date) : ISpecification<T>` | Creates a specification where the date is on or after the specified date. |
| `OnOrBefore(DateOnly date) : ISpecification<T>` | Creates a specification where the date is on or before the specified date. |
| `OnWeekday() : ISpecification<T>` | Creates a specification where the date is on a weekday. |
| `OnWeekend() : ISpecification<T>` | Creates a specification where the date is on a weekend. |
| `Today() : ISpecification<T>` | Creates a specification where the date is the current local date. |

### DateTimeOffsetSpecification of T

`class DateTimeOffsetSpecification<T>`

Specification builder for DateTimeOffset properties.

| Member | Description |
|---|---|
| `new DateTimeOffsetSpecification<T>(Expression<Func<T, DateTimeOffset>> propertySelector)` | Creates the object. |
| `new DateTimeOffsetSpecification<T>(Expression<Func<T, DateTimeOffset>> propertySelector, TimeProvider? timeProvider)` | Initializes a new instance that reads the current time from `timeProvider`, or from the system clock when it is `null`. |
| `After(DateTimeOffset date) : ISpecification<T>` | Creates a specification where the date is after the specified date. |
| `Before(DateTimeOffset date) : ISpecification<T>` | Creates a specification where the date is before the specified date. |
| `Between(DateTimeOffset start, DateTimeOffset end) : ISpecification<T>` | Creates a specification where the date is between two dates (inclusive). |
| `InTheFuture() : ISpecification<T>` | Creates a specification where the instant is in the future. |
| `InThePast() : ISpecification<T>` | Creates a specification where the instant is in the past. |
| `OlderThan(TimeSpan age) : ISpecification<T>` | Creates a specification where the instant is more than `age` in the past. |
| `WithinLast(TimeSpan duration) : ISpecification<T>` | Creates a specification where the instant lies between `duration` ago and now. |
| `WithinNext(TimeSpan duration) : ISpecification<T>` | Creates a specification where the instant lies between now and `duration` from now. |

### NullableTemporalSpecification of T

`class NullableTemporalSpecification<T>`

Specification builder for nullable DateTime properties.

| Member | Description |
|---|---|
| `new NullableTemporalSpecification<T>(Expression<Func<T, DateTime?>> propertySelector)` | Creates the object. |
| `new NullableTemporalSpecification<T>(Expression<Func<T, DateTime?>> propertySelector, TimeProvider? timeProvider)` | Initializes a new instance that reads the current time from `timeProvider`, or from the system clock when it is `null`. |
| `HasValue() : ISpecification<T>` | Creates a specification where the date has a value. |
| `HasValueAnd(Func<TemporalSpecification<T>, ISpecification<T>> configure) : ISpecification<T>` | Creates a specification where the date has a value and satisfies the inner specification. |
| `IsNull() : ISpecification<T>` | Creates a specification where the date has no value (is null). |

### TemporalSpecification of T

`class TemporalSpecification<T>`

Specification builder for DateTime properties.

| Member | Description |
|---|---|
| `new TemporalSpecification<T>(Expression<Func<T, DateTime>> propertySelector)` | Creates the object. |
| `new TemporalSpecification<T>(Expression<Func<T, DateTime>> propertySelector, TimeProvider? timeProvider)` | Initializes a new instance that reads the current time from `timeProvider`, or from the system clock when it is `null`. |
| `After(DateTime date) : ISpecification<T>` | Creates a specification where the date is after the specified date. |
| `Before(DateTime date) : ISpecification<T>` | Creates a specification where the date is before the specified date. |
| `Between(DateTime start, DateTime end) : ISpecification<T>` | Creates a specification where the date is between two dates (inclusive). |
| `InMonth(int year, int month) : ISpecification<T>` | Creates a specification where the date is in the specified month of the specified year. |
| `InTheFuture() : ISpecification<T>` | Creates a specification where the date is in the future. |
| `InThePast() : ISpecification<T>` | Creates a specification where the date is in the past. |
| `InYear(int year) : ISpecification<T>` | Creates a specification where the date is in the specified year. |
| `OlderThan(TimeSpan age) : ISpecification<T>` | Creates a specification where the date is more than `age` in the past. |
| `OnDayOfWeek(DayOfWeek dayOfWeek) : ISpecification<T>` | Creates a specification where the date is on the specified day of the week. |
| `OnOrAfter(DateTime date) : ISpecification<T>` | Creates a specification where the date is on or after the specified date. |
| `OnOrBefore(DateTime date) : ISpecification<T>` | Creates a specification where the date is on or before the specified date. |
| `OnWeekday() : ISpecification<T>` | Creates a specification where the date is on a weekday. |
| `OnWeekend() : ISpecification<T>` | Creates a specification where the date is on a weekend. |
| `TimeBetween(TimeSpan start, TimeSpan end) : ISpecification<T>` | Creates a specification where the time portion is between the specified times. |
| `Today() : ISpecification<T>` | Creates a specification where the date is today. |
| `Within(TimeSpan timeSpan) : ISpecification<T>` | Creates a specification where the date is within the specified timespan from now. |
| `WithinLast(TimeSpan duration) : ISpecification<T>` | Creates a specification where the date lies between `duration` ago and now. |
| `WithinLastDays(int days) : ISpecification<T>` | Creates a specification where the date lies between `days` days ago and now. Dates in the future are not included; this is `TemporalSpecification.WithinLast` measured in days. |
| `WithinNext(TimeSpan duration) : ISpecification<T>` | Creates a specification where the date lies between now and `duration` from now. |
| `WithinNextDays(int days) : ISpecification<T>` | Creates a specification where the date is within the next N days. |

### Temporal of T

`static class Temporal<T>`

Entry point for temporal (date/time) specifications.

| Member | Description |
|---|---|
| `For(Expression<Func<T, DateTime>> propertySelector) : TemporalSpecification<T>` | Creates a temporal specification for a DateTime property. |
| `For(Expression<Func<T, DateTime?>> propertySelector) : NullableTemporalSpecification<T>` | Creates a temporal specification for a nullable DateTime property. |
| `For(Expression<Func<T, DateTimeOffset>> propertySelector) : DateTimeOffsetSpecification<T>` | Creates a temporal specification for a DateTimeOffset property. |
| `For(Expression<Func<T, DateOnly>> propertySelector) : DateOnlySpecification<T>` | Creates a temporal specification for a DateOnly property. |
| `For(Expression<Func<T, DateTime>> propertySelector, TimeProvider? timeProvider) : TemporalSpecification<T>` | Creates a temporal specification for a DateTime property that reads the current time from `timeProvider`, or from the system clock when it is `null`. |
| `For(Expression<Func<T, DateTime?>> propertySelector, TimeProvider? timeProvider) : NullableTemporalSpecification<T>` | Creates a temporal specification for a nullable DateTime property that reads the current time from `timeProvider`, or from the system clock when it is `null`. |
| `For(Expression<Func<T, DateTimeOffset>> propertySelector, TimeProvider? timeProvider) : DateTimeOffsetSpecification<T>` | Creates a temporal specification for a DateTimeOffset property that reads the current time from `timeProvider`, or from the system clock when it is `null`. |
| `For(Expression<Func<T, DateOnly>> propertySelector, TimeProvider? timeProvider) : DateOnlySpecification<T>` | Creates a temporal specification for a DateOnly property that reads the current date from `timeProvider`, or from the system clock when it is `null`. |

## Time Travel

### SpecificationTimeline

`sealed class SpecificationTimeline`

A specification's outcome for one object over a window of time, as consecutive intervals that alternate between satisfied and not satisfied.

| Member | Description |
|---|---|
| `Changes : IReadOnlyList<TimeChange>` | Gets the instants at which the outcome changes, in order. |
| `From : DateTimeOffset` | Gets the start of the window. |
| `Intervals : IReadOnlyList<TimelineInterval>` | Gets the intervals, in order. They cover the whole window and no two adjacent ones share an outcome. |
| `IsAlwaysSatisfied : bool` | Gets a value indicating whether the specification is satisfied throughout the window. |
| `IsNeverSatisfied : bool` | Gets a value indicating whether the specification is satisfied at no point of the window. |
| `SatisfiedDuration : TimeSpan` | Gets the total time within the window during which the specification is satisfied. |
| `SatisfiedIntervals : IEnumerable<TimelineInterval>` | Gets the intervals during which the specification is satisfied. |
| `To : DateTimeOffset` | Gets the end of the window, which is not part of it. |
| `IsSatisfiedAt(DateTimeOffset instant) : bool` | Determines whether the specification is satisfied at an instant of the window. |

### TimeChange

`sealed class TimeChange`

The instant a specification's outcome for an object changes.

| Member | Description |
|---|---|
| `At : DateTimeOffset` | Gets the first instant, to the tick, at which the new outcome holds. |
| `BecomesSatisfied : bool` | Gets a value indicating whether the object starts satisfying the specification at `TimeChange.At`; false when it stops. |

### TimeTravelExtensions

`static class TimeTravelExtensions`

Time travel: evaluate a specification at any moment, ask when an object's outcome will change, and query for the objects that are about to start or stop satisfying it, all from the one rule.

| Member | Description |
|---|---|
| `AsOf<T>(this ISpecification<T> specification, DateTimeOffset instant) : ISpecification<T>` | Returns the specification as it is evaluated at a fixed instant, whatever the time when it runs. It translates wherever the original does: the instant reaches the database as a parameter. |
| `Entering<T>(this ISpecification<T> specification, TimeSpan within) : ISpecification<T>` | Returns a specification for the objects that do not satisfy this one now but will at the end of the window: trials about to convert, accounts about to become eligible. Translatable. |
| `Leaving<T>(this ISpecification<T> specification, TimeSpan within) : ISpecification<T>` | Returns a specification for the objects that satisfy this one now but will not at the end of the window: subscriptions about to lapse, warranties about to expire. Translatable. |
| `NextChange<T>(this ISpecification<T> specification, T obj, TimeSpan within, TimeProvider? timeProvider = default) : TimeChange?` | Finds the next instant within `within` at which the object starts or stops satisfying the specification, or null when its outcome does not change in that time. |
| `Shifted<T>(this ISpecification<T> specification, TimeSpan offset) : ISpecification<T>` | Returns the specification as it will be evaluated `offset` from now. Unlike `TimeTravelExtensions.AsOf` it keeps following the clock; a negative offset looks into the past. |
| `Timeline<T>(this ISpecification<T> specification, T obj, DateTimeOffset from, DateTimeOffset to, TimeSpan? resolution = default) : SpecificationTimeline` | Computes when, between `from` and `to`, the object satisfies the specification, with every change located to the tick. |
| `UpcomingChanges<T>(this IEnumerable<T> source, ISpecification<T> specification, TimeSpan within, TimeProvider? timeProvider = default) : IReadOnlyList<UpcomingChange<T>>` | Finds the items whose outcome for the specification changes within `within`, soonest first, with the instant and the direction of each change. Null items are skipped. |
| `get_IsTimeDependent<T>(ISpecification<T> specification) : bool` | Gets a value indicating whether the specification reads a clock, so its outcome for an unchanged object can change over time. |

### TimelineInterval

`sealed class TimelineInterval`

A stretch of time, from `TimelineInterval.Start` inclusive to `TimelineInterval.End` exclusive, during which a specification's outcome for an object does not change.

| Member | Description |
|---|---|
| `Duration : TimeSpan` | Gets the length of the interval. |
| `End : DateTimeOffset` | Gets the instant the interval ends, which is not part of it. |
| `IsSatisfied : bool` | Gets a value indicating whether the specification is satisfied throughout the interval. |
| `Start : DateTimeOffset` | Gets the first instant of the interval. |

### UpcomingChange of T

`sealed class UpcomingChange<T>`

An item whose outcome for a specification will change soon, and when.

| Member | Description |
|---|---|
| `Change : TimeChange` | Gets the next change of the item's outcome. |
| `Item : T` | Gets the item. |
