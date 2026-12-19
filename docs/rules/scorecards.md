---
title: "Scorecards"
description: "Score and rank objects by weighted specifications, in memory or in the database, and filter by a minimum score."
---

Some decisions are not pass or fail. You want the best leads first, or applicants who meet *enough* of the criteria. A `Scorecard<T>` gives points for each specification an object satisfies. The total is also available as an expression, so a database can sort and filter by it.

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

Scorecard<Customer> scorecard = Scorecard.For<Customer>()
    .Add(Spec.Where<Customer>(c => c.Age >= 18).Named("Adult"), 40)
    .Add(c => c.IsPremium, 40, "Premium")
    .Add(c => c.IsActive, 20, "Active")
    .Add(c => c.IsBanned, -50, "Banned");        // a negative weight is a penalty

Customer dina = new() { Name = "Dina", Age = 28, IsActive = true };

Console.WriteLine(scorecard.Score(dina));

ScoreResult result = scorecard.Evaluate(dina);
Console.WriteLine($"{result.Score} of {result.MaxScore}, ratio {result.Ratio}");

foreach (ScoreContribution part in result.Contributions)
{
    Console.WriteLine($"{part.Name}: {part.Points}");
}
```

```text
60
60 of 100, ratio 0.6
Adult: 40
Premium: 0
Active: 20
Banned: 0
```

Specification classes can be criteria as well. Give each one a name, which the breakdown shows:

```csharp
public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public class PremiumCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsPremium;
}
```

```csharp
Scorecard<Customer> fromClasses = Scorecard.For<Customer>()
    .Add(new AdultCustomer(), 40, "Adult")
    .Add(new PremiumCustomer(), 40, "Premium");

Console.WriteLine(fromClasses.Score(dina));   // 40
```

## Adding criteria

`Add(criterion, weight, name)` adds a criterion and returns the same scorecard.

- The criterion is a lambda, an `ISpecification<T>` or an instance of your own specification class. Null throws `ArgumentNullException`.
- `weight` is a `double`. Use a negative weight for a penalty.
- `name` is optional. Without it the criterion takes the name given with `Named(...)`, or a description such as `Age > 1`.

`scorecard.Criteria` lists what was added, in order. Each `ScoreCriterion<T>` has `Specification`, `Weight` and `Name`.

## Reading the score

| Call | Returns |
|------|---------|
| `Score(obj)` | The total as a `double` |
| `Evaluate(obj)` | A `ScoreResult` with a breakdown |
| `MaxScore` | The highest reachable score: the sum of the positive weights |
| `ToExpression()` | The score as `Expression<Func<T, double>>` |

| `ScoreResult` member | What it holds |
|----------------------|---------------|
| `Score` | The total |
| `MaxScore` | Same as on the scorecard |
| `Ratio` | `Score / MaxScore`. Zero when no weight is positive, and negative when penalties outweigh the points |
| `Contributions` | One `ScoreContribution` per criterion: `Name`, `Weight`, `IsSatisfied` and `Points` (the weight when satisfied, otherwise 0) |

## Ranking and filtering in the database

```csharp
IOrderedQueryable<Customer> best = scorecard.Rank(dbContext.Customers);
IQueryable<Customer> shortlist = dbContext.Customers.Where(scorecard.AtLeast(60));
```

`Rank` sorts by score, best first:

```sql
ORDER BY ((CASE
    WHEN "c"."Age" >= 18 THEN 40.0
    ELSE 0.0
END + CASE
    WHEN "c"."IsPremium" THEN 40.0
    ELSE 0.0
END) + CASE
    WHEN "c"."IsActive" THEN 20.0
    ELSE 0.0
END) + CASE
    WHEN "c"."IsBanned" THEN -50.0
    ELSE 0.0
END DESC
```

`AtLeast(60)` is an ordinary specification, satisfied by objects that score 60 or more:

```sql
WHERE ((CASE
    WHEN "c"."Age" >= 18 THEN 40.0
    ELSE 0.0
END + CASE
    WHEN "c"."IsPremium" THEN 40.0
    ELSE 0.0
END) + CASE
    WHEN "c"."IsActive" THEN 20.0
    ELSE 0.0
END) + CASE
    WHEN "c"."IsBanned" THEN -50.0
    ELSE 0.0
END >= 60.0
```

`Rank` returns an `IOrderedQueryable<T>`, so you can continue with `ThenBy`, `Skip` and `Take`. For anything else, such as selecting the score as a column, use the expression:

```csharp
Expression<Func<Customer, double>> score = scorecard.ToExpression();

var top = dbContext.Customers
    .OrderByDescending(score)
    .Take(10)
    .ToList();
```

These queries translate when every criterion does. See [What translates to SQL](#what-translates-to-sql) for criteria that do not.

## Ranking in memory

For a sequence, `Rank` returns each item with its score. Items with equal scores keep their original order.

```csharp
IReadOnlyList<(Customer Item, double Score)> ranked = scorecard.Rank(customers);

foreach ((Customer customer, double points) in ranked)
{
    Console.WriteLine($"{customer.Name}: {points}");
}
```

```text
Amal: 100
Dina: 60
Carla: 40
Basel: 20
```

## Minimum scores

`AtLeast(n)` follows the scorecard as it is now, not as it was when you called it:

- Criteria added later are included.
- A criterion that changes over time, such as one built with `OnlyWhen(Func<bool>)`, is read again on each evaluation.

So `scorecard.AtLeast(n).IsSatisfiedBy(x)` always agrees with the criteria that `Score(x)` uses, with one exception: criteria that are built on the threshold itself, described next.

In memory, `AtLeast(n).IsSatisfiedBy` adds up the criteria in order and stops as soon as the threshold is reached and no remaining weight is negative (or `NaN`). Criteria with side effects, such as an `Instrumented()` counter, may therefore not all run. `Score` and `Evaluate` always run all of them.

## Bonuses for reaching a threshold

A criterion can be built on the scorecard's own threshold, for example five extra points for everyone who qualifies.

```csharp
public sealed record Applicant(string Name, int Years, bool HasDegree, Applicant? Referrer = null);
```

```csharp
Scorecard<Applicant> card = Scorecard.For<Applicant>()
    .Add(a => a.Years >= 5, 10, "Experienced")
    .Add(a => a.HasDegree, 5, "Degree");

ISpecification<Applicant> qualified = card.AtLeast(15);
card.Add(qualified, 5, "Qualified bonus");

Applicant lina = new("Lina", Years: 6, HasDegree: true);

Console.WriteLine(card.Score(lina));
Console.WriteLine(qualified.IsSatisfiedBy(lina));
```

```text
20
True
```

This looks circular: the bonus depends on the threshold, and the threshold on the score. The rule that resolves it is simple. **The bonus is left out of the score its own threshold is checked against.** Here `AtLeast(15)` looks at `Experienced` and `Degree` only. The bonus still counts in `Score`, `Evaluate`, `ToExpression` and `Rank`, which is why Lina scores 20.

It makes no difference how the criterion refers to the threshold:

- directly: `card.Add(card.AtLeast(15), 5)`
- inside a lambda: `card.Add(a => qualified.IsSatisfiedBy(a), 5)`
- through a composite or wrapper: `qualified.And(vip)`, `Not`, `Named`, `Memoized`, `Cached`
- through another scorecard, also one for a different type, such as a person's scorecard and a company's scorecard that ask each other

### Tiers

When thresholds depend on each other, only the criterion that closes the circle is left out. A lower tier therefore counts towards a higher one:

```csharp
Scorecard<Applicant> tiers = Scorecard.For<Applicant>()
    .Add(a => a.Years >= 5, 15, "Experienced");

tiers.Add(tiers.AtLeast(15), 5, "Silver");
tiers.Add(tiers.AtLeast(20), 5, "Gold");

Console.WriteLine(tiers.Score(lina));
```

```text
25
```

The base of 15 earns `Silver`. 15 plus 5 reaches 20, which earns `Gold`.

A tier wrapped in `Memoized()` gives the same score as a plain one, in every evaluation order. An answer from which a criterion was left out because of an enclosing circle is not cached.

### Asking about another object

A criterion is left out only for the object being measured: the same instance for a class, an equal value for a struct. Asking the threshold about a *different* object is answered in full. That allows a referral bonus:

```csharp
Scorecard<Applicant> referrals = Scorecard.For<Applicant>()
    .Add(a => a.Years >= 5, 10, "Experienced");

ISpecification<Applicant> trusted = referrals.AtLeast(10);
referrals.Add(a => a.Referrer != null && trusted.IsSatisfiedBy(a.Referrer), 5, "Trusted referrer");

Applicant sami = new("Sami", Years: 8, HasDegree: false, Referrer: lina);

Console.WriteLine(referrals.Score(sami));
```

```text
15
```

Chains of referrers work. When two objects refer to each other, the circle is cut at the criterion that closes it.

### Details

- **A criterion built on the threshold is left out even when its evaluation would not have asked the threshold.** With `vip.OrElse(() => qualified)`, the criterion is left out for a VIP too. This keeps `IsSatisfiedBy` and the expression in agreement, so an in-memory filter returns the same rows as the database.
- The same holds for a criterion of a nested tier that reaches the outer threshold through `Or`, `Not` or another composite.
- Two calls of `AtLeast` with the same value on one scorecard return equal specifications (`Equals` and `GetHashCode`) and count as one threshold. A criterion that asks either is left out for both. They are also equal for `IsEquivalentTo` and `IsStructurallyEqualTo`. Thresholds of different scorecards are always distinct.
- The condition of an `OnlyWhen(Func<bool>)` that runs while a threshold checks its criteria can ask other scorecards' thresholds, or ask about another object, and gets the normal answer.
- Such a condition sees the expression of a threshold that is being evaluated on the same thread as a call to its `IsSatisfiedBy`, which a query provider cannot translate. Expressions of unrelated thresholds are complete and translate.

## What translates to SQL

A criterion that compares mapped members translates. A bonus added as a specification, like `card.Add(qualified, 5)`, also translates.

A criterion that hands the object to *code* does not. The library cannot see whether that code asks the threshold again, so inside the expression of `AtLeast` it wraps the criterion in an internal guard call. The guard makes it safe in memory, but no query provider can translate it. Entity Framework Core then throws `InvalidOperationException` ("could not be translated").

Every row assumes `card.Add(criterion, weight)` on a scorecard of type `T`, with `a` the object being scored:

| Criterion | In `AtLeast(...)` |
|-----------|-------------------|
| `a => a.HasDegree`, `a => a.Name.StartsWith("A")` | as written, translates |
| `a => qualified.IsSatisfiedBy(a)`, or about `a.Referrer` | guarded |
| `a => company.IsSatisfiedBy(a.Company)`: any specification or delegate asked about a value read from the row | guarded |
| `a => check(a)`, `check.Invoke(a)`, `DynamicInvoke`: a delegate | guarded |
| `a => Helper(a)`: your own method given the object | guarded, even when it is mapped to a database function |
| `a => Helper(qualified, a)`: a method also given a specification or a delegate | guarded |
| `a => Helper(a.Years)`: your own method given only a column | as written, can translate as a mapped function |
| `new Checker(a)`, `new Holder { Item = a }`, or a collection initializer with your own `Add` | guarded |
| `a => a == other` when `T` is a record or defines the operator | guarded |
| `a => a.ToString() != ""`, `Equals`, `CompareTo`: a virtual or interface method called on the object | guarded, unless `T` is sealed (or a struct) and does not implement the method itself |
| `string.Concat("", a)` or an interpolated string | as written |
| `a => a.Score2` where the property has no setter and its getter calls your code or a virtual method | guarded |
| an auto-property, a getter that only reads a field, any property with a setter (also a lazy-loading navigation written without proxies) | as written, translates when mapped |
| an inline lambda that is invoked in place | as written |

In this table "the object" includes another object of type `T`, an object of a type derived from `T`, a cast of either, and a sequence of them. "Your own" means any assembly whose name does not start with `System.` or `Microsoft.`.

A guarded criterion costs nothing in translation that you had before: code of this kind does not translate in `ToExpression()` or `Rank` either. The one exception is a method that you mapped to a database function and that takes the entity.

### Keeping a criterion translatable

A specification asked about a value that does not come from the row is not a problem in itself. `c => c.ParentId == null && admin.IsSatisfiedBy(currentUser)` translates, because its answer is the same for every row. The exception is when that value has the scorecard's own type `T`, for example the current customer in a scorecard of customers. Then compute the answer first:

```csharp
bool isAdmin = admin.IsSatisfiedBy(currentUser);   // evaluated once, before the query

Scorecard<Customer> visible = Scorecard.For<Customer>()
    .Add(c => c.IsActive && isAdmin, 10, "Visible to admins");

List<Customer> found = dbContext.Customers.Where(visible.AtLeast(10)).ToList();
```

### What the guard does not see

Three cases are not fully covered:

- The getter of a property **with** a setter is not inspected. If it asks the threshold about the object being scored, `IsSatisfiedBy` leaves the criterion out but the compiled expression may count it, so the two can disagree.
- An override of a getter in a type derived from `T` is not inspected.
- An abstract getter is guarded unless `T` implements it, so a criterion that reads a property `T` leaves abstract does not translate.

For other properties the library looks at the getter that really runs: the implementation of an interface property, also one inherited from a base class, or the most derived override that `T` uses.

## Cost of many tiers

Each tier adds its own copy of the lower score to the expression, so the expression grows quickly. A handful of tiers is fine. Eight tiers already produce tens of thousands of expression nodes and a very large SQL statement, so use fewer, or compute the tiers in memory.

In memory the cost stays low. `Score`, `Evaluate` and `AtLeast(n).IsSatisfiedBy` evaluate `And`, `Or` and `Not` around a tier through their operands, without building the tier's expression. Two shapes are slower:

- A tier inside `Named` is evaluated through its expression.
- A composite of a threshold that is asked both from inside and from outside that threshold's evaluation is recompiled at each switch, which takes about a millisecond. Keep one instance in a variable and wrap it in `Cached()` or `Memoized()`.

Tiers that are wrapped or combined (`Named`, `Memoized`, `tier.And(spec)`) produce expressions of the same size as plain ones.

## Edge cases and limits

- A scorecard without criteria scores 0 for every object.
- A criterion that can never be satisfied, such as a tier out of reach or `Spec.None<T>()`, is left out of the score expression. When that applies to every criterion, the expression is `x => 0`.
- A scorecard is mutable and has no locking. Add all criteria before you share it between threads.
- `Rank` throws `ArgumentNullException` for a null source.
- `Scorecard.For<T>()` and `new Scorecard<T>()` are equivalent.

## See also

- [Counting specifications](../core/counting.md): `AtLeast(2, a, b, c)` when all criteria weigh the same.
- [Policies](policies.md): when every rule must hold.
- [Performance](../core/performance.md): `Cached` and `Memoized`.
- [Examples](../guides/examples.md): ranking leads with a scorecard.
