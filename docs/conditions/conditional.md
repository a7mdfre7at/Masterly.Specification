---
title: "Conditional rules"
description: "Switch a rule on or off with OnlyWhen and SkipWhen, choose between rules with When and Otherwise, and handle optional filters."
---

Some rules apply only in some situations: a filter the user switched on, a check behind a feature setting, a limit that is different for premium invoices. These methods express that in the specification, so you do not need `if` statements around your queries.

```csharp
using Masterly.Specification;

public class Invoice
{
    public int Id { get; set; }
    public int Amount { get; set; }
    public bool IsApproved { get; set; }
    public string Type { get; set; } = "Standard";
}

ISpecification<Invoice> approved = Spec.Where<Invoice>(i => i.IsApproved);
ISpecification<Invoice> highValue = Spec.Where<Invoice>(i => i.Amount > 1000);

bool onlyHighValue = false;   // for example a checkbox in a search form

ISpecification<Invoice> search = approved.And(highValue.OnlyWhen(onlyHighValue));

Invoice small = new() { Amount = 150, IsApproved = true };
Console.WriteLine(search.IsSatisfiedBy(small));   // True
```

## Overview

| Method | What it does | Translates to SQL |
|--------|--------------|-------------------|
| `spec.OnlyWhen(condition)` | Applies the rule when the condition is true, otherwise passes everything | Yes |
| `spec.SkipWhen(condition)` | Passes everything when the condition is true, otherwise applies the rule | Yes |
| `spec.AsOptional()` | Turns a null specification into one that passes everything | Yes |
| `spec.Chain(others)` | Joins several specifications with and | Yes |
| `spec.AndThen(factory)`, `spec.OrElse(factory)` | And / or with a second specification that is created only when needed | Yes |
| `When(condition, rule)` with `Otherwise(rule)` | Chooses a rule **per object** | No, in memory only |

The translatable methods translate when the rules inside them do.

## OnlyWhen and SkipWhen

Both accept a `bool` or a `Func<bool>`. The difference is when the condition is read:

| Overload | Condition is read | Result |
|----------|-------------------|--------|
| `bool` | Once, when you call the method | The specification itself, or an `AnySpecification<T>` |
| `Func<bool>` | Each time the specification is evaluated or its expression is requested | A specification that follows the setting |

Use the delegate for a specification that lives longer than one request:

```csharp
public class BillingSettings
{
    public bool RequireApproval { get; set; } = true;
}
```

```csharp
BillingSettings settings = new();
ISpecification<Invoice> payable = approved.OnlyWhen(() => settings.RequireApproval);

Invoice open = new() { Amount = 150, IsApproved = false };

bool whileRequired = payable.IsSatisfiedBy(open);    // false

settings.RequireApproval = false;
bool afterChange = payable.IsSatisfiedBy(open);      // true
```

`SkipWhen` is the same with the condition turned around:

```csharp
ISpecification<Invoice> checkedInvoice = approved.SkipWhen(() => !settings.RequireApproval);
```

A database query reads the condition when the query is built. The condition itself is not part of the SQL. While the rule is off, it adds nothing to the filter.

### In a specification class

`OnlyWhen` and `SkipWhen` work on classes too. If the rule always depends on the setting, put the setting in the class:

```csharp
using System.Linq.Expressions;

public class ApprovedInvoice : Specification<Invoice>
{
    public override Expression<Func<Invoice, bool>> ToExpression() => i => i.IsApproved;
}

public class PayableInvoice(BillingSettings settings) : Specification<Invoice>
{
    private readonly ISpecification<Invoice> _rule = new ApprovedInvoice().OnlyWhen(() => settings.RequireApproval);

    public override Expression<Func<Invoice, bool>> ToExpression() => _rule.ToExpression();
}
```

```csharp
BillingSettings strict = new() { RequireApproval = true };
PayableInvoice payableInvoice = new(strict);

bool withApproval = payableInvoice.IsSatisfiedBy(open);      // false

strict.RequireApproval = false;
bool withoutApproval = payableInvoice.IsSatisfiedBy(open);   // true
```

## Optional filters

`AsOptional()` works on a null reference, so a method can return `null` for "no filter":

```csharp
ISpecification<Invoice>? TypeFilter(string? type) =>
    type is null ? null : Spec.Where<Invoice>(i => i.Type == type);

ISpecification<Invoice> noFilter = TypeFilter(null).AsOptional();
ISpecification<Invoice> premiumOnly = TypeFilter("Premium").AsOptional();

bool passes = noFilter.IsSatisfiedBy(small);          // true
bool isPremium = premiumOnly.IsSatisfiedBy(small);    // false
```

## Chain

`Chain` adds several specifications to the first one with and. With no arguments it returns the first one.

```csharp
ISpecification<Invoice> chained = approved.Chain(highValue, premiumOnly);
// the same as approved.And(highValue).And(premiumOnly)
```

## Choosing a rule per object

`When(...).Otherwise(...)` looks at each object and decides which rule it must satisfy. Here premium invoices must be high in value, and all others must be approved:

```csharp
ISpecification<Invoice> byType = PipelineExtensions
    .When(i => i.Type == "Premium", highValue)
    .Otherwise(approved);

bool premiumLow = byType.IsSatisfiedBy(new() { Type = "Premium", Amount = 500, IsApproved = true });   // false
bool standard = byType.IsSatisfiedBy(new() { Type = "Standard", Amount = 500, IsApproved = true });    // true
```

Finish the builder with one of three methods:

| Method | When the condition is false |
|--------|------------------------------|
| `Otherwise(specification)` | The given specification applies |
| `OtherwisePass()` | The object passes |
| `OtherwiseFail()` | The object fails |

You can start from a specification instead. It must then hold in every case, in addition to the chosen rule:

```csharp
// approved AND (premium ? highValue : pass)
ISpecification<Invoice> approvedAndChecked = approved
    .When(i => i.Type == "Premium", highValue)
    .OtherwisePass();

bool ok = approvedAndChecked.IsSatisfiedBy(small);   // true
```

`ConditionalSpecification<T>` is the class behind it. Without a third argument, objects that do not meet the condition pass:

```csharp
ConditionalSpecification<Invoice> direct = new(i => i.Type == "Premium", highValue, approved);
ConditionalSpecification<Invoice> passOtherwise = new(i => i.Type == "Premium", highValue);
```

### A version for database queries

The condition of `When` is a compiled `Func<T, bool>`, which a query provider cannot look into. Entity Framework Core throws `InvalidOperationException` for such a query. Write the condition as a specification and use `Implies` and `Or` instead:

```csharp
ISpecification<Invoice> premium = Spec.Where<Invoice>(i => i.Type == "Premium");

// premium invoices need a high value, all others need approval
ISpecification<Invoice> translatable = premium.Implies(highValue).And(premium.Or(approved));

// db.Invoices is a DbSet<Invoice> from your application
IQueryable<int> ids = db.Invoices.Where(translatable).Select(i => i.Id);
```

```sql
SELECT [i].[Id]
FROM [Invoices] AS [i]
WHERE ([i].[Type] <> N'Premium' OR [i].[Amount] > 1000) AND ([i].[Type] = N'Premium' OR [i].[IsApproved] = CAST(1 AS bit))
```

## Creating the second rule only when needed

`And` and `Or` already stop early when they evaluate. `AndThen` and `OrElse` go further: they take a factory and do not even create the second specification until its answer is needed. Use them when creating it is expensive, for example because it loads a list.

```csharp
ISpecification<Invoice> LoadAllowedTypes()
{
    Console.WriteLine("loading");
    HashSet<string> allowed = ["Standard", "Premium"];
    return Spec.Where<Invoice>(i => allowed.Contains(i.Type));
}

ISpecification<Invoice> lazy = approved.AndThen(LoadAllowedTypes);

bool rejected = lazy.IsSatisfiedBy(open);    // false, and nothing is loaded
bool accepted = lazy.IsSatisfiedBy(small);   // true
```

```text
loading
```

- `AndThen` calls the factory only when the first specification passes, `OrElse` only when it fails.
- The factory runs on **every** evaluation that needs it. Keep the result yourself if you want to create it once.
- `ToExpression()` always calls the factory, because a query needs the whole condition.

## Edge cases and limits

- **Null arguments.** A null specification, condition, delegate or factory throws `ArgumentNullException`, with two exceptions: `AsOptional()` accepts null, and so does the third constructor argument of `ConditionalSpecification<T>`.
- **Long else-if ladders.** You can nest `When(...).Otherwise(...)` in either branch of another to any length, and chain `OnlyWhen` / `SkipWhen` with delegates, or `AndThen` / `OrElse`, without limit. Evaluation, the expression and the explaining features follow them in a loop. A ladder of 100,000 steps runs on a 1 MB stack.
- **Mixed nesting uses the stack.** That does not hold when the kinds alternate, such as a conditional inside an `OnlyWhen` inside a conditional, or when you start from a specification with `spec.When(...)`, which wraps the ladder in an `And`. A few hundred levels are fine, hundreds of thousands are not.
- **Shared branches.** A conditional used in both branches of another is built once and shared in the expression.
- **Subclasses.** If you derive from `ConditionalSpecification<T>`, your own `IsSatisfiedBy` and `ToExpression` are used, also inside a ladder.

## See also

- [Fluent builder](../core/builder.md): add conditions with normal `if` statements
- [Combining](../core/combining.md): `Implies` for "if this, then that" rules
- [Parameterized specifications](parameterized.md): rules that follow a changing value
