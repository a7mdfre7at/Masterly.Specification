---
title: "Policies"
description: "Group specifications into a named policy that reports every broken rule with a code, a message and a severity, and reuse it as a query filter."
---

`IsSatisfiedBy` answers yes or no. A person filling in a form needs more: every rule they broke, in words, with a code your front end can react to. A `Policy<T>` is a named set of rules that produces that report. Each rule is an ordinary specification, so the same policy can also filter a database query.

```csharp
using Masterly.Specification;

ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18).Named("Adult");

Policy<Customer> policy = Policy.For<Customer>("Loan eligibility")
    .Require(adult.WithMessage("Applicant must be an adult").WithCode("AGE-01"))
    .Require(c => c.Balance >= 10000, "Balance must be at least 10,000", "BAL-01")
    .Forbid(c => c.IsBanned, "Applicant is banned", "BAN-01")
    .Warn(c => c.IsActive, "Applicant's account is inactive")
    .Inform(c => c.Email != null, "No e-mail address on file");

Customer basel = new() { Name = "Basel", Age = 17, Balance = 500 };

PolicyResult result = policy.Evaluate(basel);

Console.WriteLine(result.IsSatisfied);
Console.WriteLine(result);
```

```text
False
Policy 'Loan eligibility' not satisfied:
  - [Error] AGE-01: Applicant must be an adult
  - [Error] BAL-01: Balance must be at least 10,000
  - [Warning] Applicant's account is inactive
  - [Info] No e-mail address on file
```

`Evaluate` checks every rule and never stops early, so one call returns the full list. A broken warning or informational rule appears in the report but does not make the policy fail.

## Rules from classes

Pass instances of your specification classes to the same methods. To give the whole policy one home, keep it in a static field:

```csharp
using System.Linq.Expressions;

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class MinimumBalance(decimal minimum) : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Balance >= minimum;
}

public class BannedCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsBanned;
}

public static class CustomerPolicies
{
    public static readonly Policy<Customer> Loan = Policy.For<Customer>("Loan eligibility")
        .Require(new AdultCustomer(), "Applicant must be an adult", "AGE-01")
        .Require(new MinimumBalance(10000), "Balance must be at least 10,000", "BAL-01")
        .Forbid(new BannedCustomer(), "Applicant is banned", "BAN-01");
}
```

```csharp
Console.WriteLine(CustomerPolicies.Loan.Evaluate(basel));
```

```text
Policy 'Loan eligibility' not satisfied:
  - [Error] AGE-01: Applicant must be an adult
  - [Error] BAL-01: Balance must be at least 10,000
```

## Adding rules

| Method | The object must | Severity | Fails the policy |
|--------|-----------------|----------|------------------|
| `Require(rule, message, code)` | satisfy the rule | `Error` | yes |
| `Forbid(rule, message, code)` | **not** satisfy the rule | `Error` | yes |
| `Warn(rule, message, code)` | satisfy the rule | `Warning` | no |
| `Inform(rule, message, code)` | satisfy the rule | `Info` | no |

- The rule is a lambda, an `ISpecification<T>` or an instance of your own specification class.
- `message` and `code` are optional.
- Each method adds to the policy and returns the same policy, so calls can be chained.
- A null rule throws `ArgumentNullException`.

### Names, messages and codes

A rule takes its text from the first source that has one:

| Property | First choice | Then | Otherwise |
|----------|--------------|------|-----------|
| `Message` | the `message` argument | `WithMessage(...)` on the specification | a generated sentence |
| `Code` | the `code` argument | `WithCode(...)` on the specification | null |
| `Name` | `Named(...)` on the specification | | null |

The generated sentence uses the name when there is one, and otherwise a description of the condition. An instance of a specification class has no name either, so use `Named`, or pass a message:

```csharp
Policy<Customer> terse = Policy.For<Customer>()
    .Require(c => c.Age >= 18)
    .Require(adult)
    .Forbid(c => c.IsBanned);

foreach (PolicyRule<Customer> rule in terse.Rules)
{
    Console.WriteLine($"[{rule.Severity}] {rule.Message}");
}
```

```text
[Error] Age >= 18 was not satisfied
[Error] Adult was not satisfied
[Error] IsBanned must not be satisfied
```

## Reading the result

```csharp
foreach (PolicyViolation violation in result.Errors)
{
    Console.WriteLine($"{violation.Code}: {violation.Message} (rule: {violation.RuleName ?? "unnamed"})");
}
```

```text
AGE-01: Applicant must be an adult (rule: Adult)
BAL-01: Balance must be at least 10,000 (rule: unnamed)
```

`PolicyResult`:

| Member | What it holds |
|--------|---------------|
| `PolicyName` | The name given to `Policy.For`, or null |
| `IsSatisfied` | `true` when no `Error` rule is broken |
| `Violations` | Every broken rule of any severity, in the order the rules were added |
| `Errors` | Broken `Require` and `Forbid` rules |
| `Warnings` | Broken `Warn` rules |
| `Notices` | Broken `Inform` rules |
| `ThrowIfFailed()` | Throws `PolicyViolationException` when `IsSatisfied` is `false` |
| `ToString()` | The report shown above |

Each `PolicyViolation` has `RuleName`, `Code`, `Message` and `Severity`. Its `ToString()` is one line, such as `[Error] AGE-01: Applicant must be an adult`.

The first line of the report also tells a clean pass from a pass with remarks: `satisfied`, `satisfied with warnings:` or `satisfied with notices:`.

If you only need the yes or no answer, `policy.IsSatisfiedBy(customer)` looks at the `Error` rules alone and stops at the first broken one.

## Throwing instead of reporting

`EnsureSatisfiedBy` evaluates the policy and throws when it fails. Use it as a guard at the start of an operation.

```csharp
try
{
    policy.EnsureSatisfiedBy(basel);
}
catch (PolicyViolationException exception)
{
    Console.WriteLine(string.Join(" | ", exception.Reasons));
    Console.WriteLine(exception.Result.Warnings.Count());
}
```

```text
Applicant must be an adult | Balance must be at least 10,000
1
```

`PolicyViolationException` derives from `SpecificationNotSatisfiedException`:

- `Result` is the full `PolicyResult`, including warnings and notices.
- `Reasons` holds the messages of the errors only.
- `Message` is the text of the report.

`policy.Evaluate(customer).ThrowIfFailed()` does the same in two steps, for example to log the warnings first.

### Guarding with a single specification

You do not need a policy to guard one rule. `EnsureSatisfiedBy` also exists on every specification, with an optional opening sentence:

```csharp
try
{
    adult.EnsureSatisfiedBy(basel, "Cannot open an account");
}
catch (SpecificationNotSatisfiedException exception)
{
    Console.WriteLine(exception.Message);
}
```

```text
Cannot open an account: Adult: Age >= 18 was not satisfied (Age = 17).
```

It throws `SpecificationNotSatisfiedException`. `Reasons` holds one sentence per condition that caused the failure, with the values it saw. Without the argument, the message starts with `The specification was not satisfied`.

## Rules for some objects only

`When` adds rules that apply only to objects that satisfy a condition. Other objects pass them.

```csharp
Policy<Customer> loans = Policy.For<Customer>("Loans")
    .Require(adult)
    .When(c => c.IsEmployee, rules => rules
        .Require(c => c.Balance <= 50000, "Staff loans are capped", "STAFF-01")
        .Forbid(c => c.IsPremium, "Staff cannot use the premium product", "STAFF-02"));

Customer staff = new() { Name = "Rana", Age = 30, Balance = 80000, IsEmployee = true };
Customer client = new() { Name = "Omar", Age = 30, Balance = 80000 };

Console.WriteLine(loans.Evaluate(staff));
Console.WriteLine(loans.Evaluate(client));
```

```text
Policy 'Loans' not satisfied:
  - [Error] STAFF-01: Staff loans are capped
Policy 'Loans' satisfied
```

- The condition is a lambda, an `ISpecification<T>` or a specification class instance.
- Every method works inside the block: `Require`, `Forbid`, `Warn`, `Inform`, `Include` and a nested `When`. With nested conditions, all of them must hold for the rule to apply.
- The rule is stored as "condition implies rule", so it still translates to SQL.

## Reusing another policy

`Include` copies every rule of another policy, with its severity, message and code.

```csharp
Policy<Customer> common = Policy.For<Customer>("Common")
    .Require(adult)
    .Forbid(c => c.IsBanned, "Applicant is banned", "BAN-01");

Policy<Customer> mortgage = Policy.For<Customer>("Mortgage")
    .Include(common)
    .Require(c => c.Balance >= 50000, "Deposit is too small", "DEP-01");
```

The rules are copied when `Include` is called. Rules added to `common` later do not reach `mortgage`.

## Filtering a query

`ToSpecification()` returns one specification that is satisfied exactly when the policy is. Only the `Error` rules take part.

```csharp
IQueryable<Customer> eligible = dbContext.Customers.Where(policy.ToSpecification());
```

```sql
WHERE "c"."Age" >= 18 AND ef_compare("c"."Balance", '10000.0') >= 0 AND NOT ("c"."IsBanned")
```

(`ef_compare` is how the SQLite provider compares `decimal` columns. Other databases use a plain `>=`.)

The query translates when every `Require` and `Forbid` rule does. `Warn` and `Inform` rules may use code a database cannot run, because they are never sent.

## What would make the object comply?

`HowToComply` searches for the smallest set of changes that satisfies the policy:

```csharp
Console.WriteLine(policy.HowToComply(basel));
```

```text
- Age: 17 -> 18, Balance: 500 -> 10000
```

See [Counterfactuals](../explaining/counterfactuals.md) for its options.

## Inspecting the rules

`policy.Name` is the policy's name. `policy.Rules` lists the rules in order, for example to show them on a settings page. A `PolicyRule<T>` has `Name`, `Code`, `Message`, `Severity` and `Specification`. For a `Forbid` rule, `Specification` is the negated condition: it is always what the object *must* satisfy.

`Policy.For<T>(name)` and `new Policy<T>(name)` are equivalent. The name is optional.

## Edge cases and limits

- A policy without rules is always satisfied. Without `Error` rules, `ToSpecification()` matches everything.
- `ToSpecification()` uses the rules present at that moment. Rules added later do not change the specification it returned.
- A policy is mutable while you build it and has no locking. Build it completely, then share it. Evaluating a finished policy from several threads is safe when its specifications are.
- A rule that throws, for example by reading a member of a null reference, stops `Evaluate` with that exception. Write null checks into the rule.
- Rules are synchronous. For checks that need a database or a service, see [Async specifications](async.md).

## See also

- [Named specifications](../explaining/named.md): `Named`, `WithMessage` and `WithCode`.
- [Counterfactuals](../explaining/counterfactuals.md): more on `HowToComply`.
- [Scorecards](scorecards.md): when objects earn points instead of passing or failing.
- [Examples](../guides/examples.md): a loan approval from start to finish.
