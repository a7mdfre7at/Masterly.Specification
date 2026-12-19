---
title: "Examples"
description: "Five complete scenarios: loan approval, product search, customer segments from JSON, lead ranking and campaign windows."
---

Each example solves one realistic problem from start to finish and links to the pages that explain the parts. The samples assume:

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

using Masterly.Specification.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
```

The last two lines and `dbContext` are needed only where a database is involved. See [Entity Framework Core](../querying/entity-framework-core.md).

| Example | Uses |
|---------|------|
| [Loan approval](#loan-approval) | specification classes, policy, counterfactuals |
| [Product search](#product-search) | query specification, text search, ordering from text, paging |
| [Customer segments from JSON](#customer-segments-from-json) | JSON rules, allowed fields, composition |
| [Lead ranking](#lead-ranking) | scorecard, ranking and filtering in the database |
| [Campaign windows](#campaign-windows) | a specification class with a clock, temporal rules, time travel |

## Loan approval

**Problem.** An application is checked against several rules. The applicant should see every reason for a refusal, and what they could change.

Rules with a name in the business are classes. Conditions that only this policy needs stay inline:

```csharp
public class LoanApplication
{
    public string Applicant { get; set; } = "";
    public int Age { get; set; }
    public decimal MonthlyIncome { get; set; }
    public decimal Amount { get; set; }
    public int MonthsEmployed { get; set; }
    public bool HasDefaulted { get; set; }
    public bool HasGuarantor { get; set; }
}

public class AdultApplicant : Specification<LoanApplication>
{
    public override Expression<Func<LoanApplication, bool>> ToExpression() => a => a.Age >= 18;
}

public class EnoughIncome(decimal minimum) : Specification<LoanApplication>
{
    public override Expression<Func<LoanApplication, bool>> ToExpression() => a => a.MonthlyIncome >= minimum;
}

public static class LoanRules
{
    public static readonly Policy<LoanApplication> Approval = Policy.For<LoanApplication>("Loan approval")
        .Require(new AdultApplicant(), "Applicants must be at least 18", "LOAN-AGE")
        .Require(new EnoughIncome(1000), "The monthly income is below 1,000", "LOAN-INCOME")
        .Require(a => a.Amount <= 20000, "Loans are limited to 20,000", "LOAN-LIMIT")
        .Forbid(a => a.HasDefaulted, "There is an earlier default on file", "LOAN-DEFAULT")
        .When(a => a.MonthsEmployed < 12, rules => rules
            .Require(a => a.HasGuarantor, "New employees need a guarantor", "LOAN-GUARANTOR"))
        .Warn(a => a.MonthsEmployed >= 24, "Employed for less than two years");
}
```

Evaluating an application reports everything that is wrong, with codes the front end can translate:

```csharp
LoanApplication application = new()
{
    Applicant = "Huda", Age = 29, MonthlyIncome = 1500, Amount = 25000, MonthsEmployed = 8
};

PolicyResult decision = LoanRules.Approval.Evaluate(application);
Console.WriteLine(decision);
```

```text
Policy 'Loan approval' not satisfied:
  - [Error] LOAN-LIMIT: Loans are limited to 20,000
  - [Error] LOAN-GUARANTOR: New employees need a guarantor
  - [Warning] Employed for less than two years
```

`HowToComply` finds the smallest changes that would lead to approval. Freeze what the applicant cannot change, and say that time only moves forward:

```csharp
CounterfactualResult advice = LoanRules.Approval.HowToComply(application, options => options
    .Freeze(a => a.Age)
    .Freeze(a => a.MonthlyIncome)
    .OnlyIncrease(a => a.MonthsEmployed));

foreach (Counterfactual option in advice.Alternatives)
{
    Console.WriteLine(option);
}
```

```text
Amount: 25000 -> 20000, MonthsEmployed: 8 -> 12
Amount: 25000 -> 20000, HasGuarantor: false -> true
```

Each line is one alternative. Huda can ask for less and bring a guarantor, or ask for less and wait until she has worked for a year. The warning is not part of the search, because warnings do not block approval.

**Where to go from here**

- `LoanRules.Approval.EnsureSatisfiedBy(application)` throws in the service that pays out the loan.
- `LoanRules.Approval.ToSpecification()` finds all stored applications that could be approved today.
- Read more in [Policies](../rules/policies.md) and [Counterfactuals](../explaining/counterfactuals.md).

## Product search

**Problem.** A shop page has a search box, optional filters, a sort menu and page numbers. All of it arrives as request parameters, and only sellable products may ever appear.

```csharp
public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Brand { get; set; } = "";
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public bool IsListed { get; set; }
}

public record ProductRow(int Id, string Name, decimal Price);

public record ProductFilter(string? Text, string? Brand, decimal? MaxPrice, string? Sort, int Page = 1, int PageSize = 20);
```

One class describes the whole query:

```csharp
public class ProductSearch : QuerySpecification<Product, ProductRow>
{
    public static readonly ISpecification<Product> Sellable =
        Spec.Where<Product>(p => p.IsListed && p.Stock > 0).Named("Sellable");

    public ProductSearch(ProductFilter filter)
    {
        Where(Sellable);
        Where(p => p.Brand == filter.Brand, condition: filter.Brand is not null);
        Where(p => p.Price <= filter.MaxPrice, condition: filter.MaxPrice is not null);
        SearchFor(filter.Text, p => p.Name, p => p.Description);

        if (filter.Sort is null)
            OrderBy(p => p.Name);
        else
            OrderBy(filter.Sort, "Name", "Price");   // only these two may be sorted by

        ThenBy(p => p.Id);                           // a unique last key keeps pages stable
        Page(filter.Page, filter.PageSize);
        AsNoTracking();
        Select(p => new ProductRow(p.Id, p.Name, p.Price));
    }
}
```

A `condition` that is `false` skips the call, so optional filters need no `if`. `SearchFor` ignores an empty search box and treats `%` and `_` in the user's text as ordinary characters.

```csharp
// dbContext and cancellationToken come from your application
ProductFilter filter = new(Text: "lamp", Brand: null, MaxPrice: 200, Sort: "price desc", Page: 1, PageSize: 2);

PagedResult<ProductRow> page = await dbContext.Products
    .ToPagedResultAsync(new ProductSearch(filter), cancellationToken: cancellationToken);

foreach (ProductRow row in page.Items)
{
    Console.WriteLine($"{row.Name}: {row.Price}");
}

Console.WriteLine($"page {page.PageNumber} of {page.TotalPages}, {page.TotalCount} products, next page: {page.HasNextPage}");
```

```text
Desk: 190.0
Floor lamp: 80.0
page 1 of 2, 3 products, next page: True
```

The page is read with one SQL statement, and a second one counts the matches:

```sql
.param set @filter_MaxPrice '200.0'
.param set @Value '%lamp%'
.param set @Value2 '%lamp%'
.param set @p4 2
.param set @p 0

SELECT "p"."Id", "p"."Name", "p"."Price"
FROM "Products" AS "p"
WHERE "p"."IsListed" AND "p"."Stock" > 0 AND ef_compare("p"."Price", @filter_MaxPrice) <= 0 AND ("p"."Name" LIKE @Value ESCAPE '\' OR "p"."Description" LIKE @Value2 ESCAPE '\')
ORDER BY "p"."Price" COLLATE EF_DECIMAL DESC, "p"."Id"
LIMIT @p4 OFFSET @p
```

Sorting by anything else, such as `stock`, throws an `ArgumentException` with the message `Sorting by 'stock' is not allowed.` Turn it into a "bad request" answer.

**Where to go from here**

- `ProductSearch.Sellable` is an ordinary specification. Use it again when an item is added to the cart.
- For endless scrolling, replace page numbers with keyset paging. See [Paging](../querying/paging.md).
- Read more in [Query specifications](../querying/query-specifications.md).

## Customer segments from JSON

**Problem.** The marketing team builds segments in a rule editor. The rules are stored as JSON and must be safe to run: no access to other columns, and never customers who cannot be contacted.

```csharp
public class SavedSegment
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string RulesJson { get; set; } = "";
}

public static class Segments
{
    private static readonly SpecificationParseOptions Options = new()
    {
        AllowedFields = ["Name", "Age", "Balance", "IsPremium", "Address.City"]
    };

    // Reads the rules, and refuses anything a segment may not use.
    public static bool TryRead(string json, out ISpecification<Customer>? segment, out string? error)
    {
        try
        {
            segment = Spec.FromJson<Customer>(json, Options);
            error = null;
            return true;
        }
        catch (SpecificationParseException exception)
        {
            segment = null;
            error = exception.Message;
            return false;
        }
    }
}
```

Read the rules when a segment is saved, to show mistakes at once, and again when it is used. The application's own condition is added outside the stored rules, so no rule can remove it:

```csharp
SavedSegment saved = new()
{
    Name = "Wealthy in Amman",
    RulesJson = """
        {
          "logic": "and",
          "rules": [
            { "field": "Balance", "operator": "ge", "value": 100000 },
            { "field": "Address.City", "operator": "eq", "value": "Amman" }
          ]
        }
        """
};

ISpecification<Customer> reachable = Spec.Where<Customer>(c => c.IsActive && !c.IsBanned && c.Email != null);

if (Segments.TryRead(saved.RulesJson, out ISpecification<Customer>? segment, out string? error))
{
    List<Customer> audience = await dbContext.Customers
        .Where(reachable.And(segment!))
        .ToListAsync(cancellationToken);

    Console.WriteLine($"{FilterRule.FromJson(saved.RulesJson)}");
    Console.WriteLine(string.Join(", ", audience.Select(c => c.Name)));
}

Segments.TryRead("""{ "field": "Email", "operator": "contains", "value": "@" }""", out _, out error);
Console.WriteLine(error);
```

```text
Balance >= 100000 and Address.City == 'Amman'
Amal
Field 'Email' is not allowed in filters.
```

`Email` is not in the allowed list, so a segment cannot be used to find out addresses.

**Where to go from here**

- Show the segment as text with `FilterRule.ToString()`, as above, or with [`Describe`](../explaining/describing.md).
- Seed the editor from a rule written in code with `ToJson()`. See [Serializing specifications](../dynamic/serializing.md).
- Read more in [JSON rules](../dynamic/json-rules.md) and [Text filters](../dynamic/text-filters.md).

## Lead ranking

**Problem.** Sales should call the most promising leads first, skip the weak ones, and see why a lead is on the list.

```csharp
public class Lead
{
    public int Id { get; set; }
    public string Company { get; set; } = "";
    public int Employees { get; set; }
    public string Country { get; set; } = "";
    public int EmailsOpened { get; set; }
    public bool RequestedDemo { get; set; }
    public bool IsCompetitor { get; set; }
}

public static class LeadScoring
{
    public static readonly Scorecard<Lead> Card = Scorecard.For<Lead>()
        .Add(l => l.RequestedDemo, 40, "Requested a demo")
        .Add(l => l.Employees >= 50, 25, "Company size")
        .Add(l => l.Country == "JO" || l.Country == "AE", 20, "Served country")
        .Add(l => l.EmailsOpened >= 3, 15, "Engaged")
        .Add(l => l.IsCompetitor, -100, "Competitor");

    public static readonly ISpecification<Lead> Hot = Card.AtLeast(60).Named("Hot lead");
}
```

Both the filter and the order run in the database. The explanation is calculated in memory for the rows that were loaded:

```csharp
List<Lead> callList = await LeadScoring.Card
    .Rank(dbContext.Leads.Where(LeadScoring.Hot))
    .Take(20)
    .ToListAsync(cancellationToken);

foreach (Lead lead in callList)
{
    ScoreResult score = LeadScoring.Card.Evaluate(lead);
    IEnumerable<string> reasons = score.Contributions.Where(c => c.IsSatisfied).Select(c => c.Name);

    Console.WriteLine($"{lead.Company}: {score.Score} ({string.Join(", ", reasons)})");
}
```

```text
Petra Foods: 100 (Requested a demo, Company size, Served country, Engaged)
Wadi Labs: 75 (Requested a demo, Served country, Engaged)
```

A company that asked for a demo but is a competitor ends up far below the limit, because its penalty outweighs the other points.

**Where to go from here**

- Change a weight in one place, and the ranking, the filter and the explanation follow.
- Read more in [Scorecards](../rules/scorecards.md).

## Campaign windows

**Problem.** A campaign is live between two dates unless it is paused. You need the live campaigns, a preview for a given day, reminders for those about to start or end, and exact times for a scheduler. All of it should come from one rule.

```csharp
public class Campaign
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime StartsAt { get; set; }   // UTC
    public DateTime EndsAt { get; set; }     // UTC
    public bool IsPaused { get; set; }

    public override string ToString() => Name;
}

public class LiveCampaign(TimeProvider clock) : Specification<Campaign>
{
    private readonly ISpecification<Campaign> _rule =
        Temporal<Campaign>.For(c => c.StartsAt, clock).InThePast()
            .And(Temporal<Campaign>.For(c => c.EndsAt, clock).InTheFuture())
            .And(Spec.Where<Campaign>(c => !c.IsPaused));

    public override Expression<Func<Campaign, bool>> ToExpression() => _rule.ToExpression();
}
```

Passing the clock in makes the rule testable. From this one rule, the other questions follow:

```csharp
// clock is TimeProvider.System in production. Here it is fixed at 10 March 2026, 08:00 UTC.
ISpecification<Campaign> live = new LiveCampaign(clock);

async Task Print(string label, ISpecification<Campaign> rule)
{
    List<string> names = await dbContext.Campaigns.Where(rule).Select(c => c.Name).ToListAsync();
    Console.WriteLine($"{label}: {string.Join(", ", names)}");
}

await Print("Live now", live);
await Print("Live on 15 March", live.AsOf(new DateTimeOffset(2026, 3, 15, 12, 0, 0, TimeSpan.Zero)));
await Print("Start within 7 days", live.Entering(TimeSpan.FromDays(7)));
await Print("End within 7 days", live.Leaving(TimeSpan.FromDays(7)));
```

```text
Live now: Spring sale, Ramadan offers
Live on 15 March: Ramadan offers, Summer preview
Start within 7 days: Summer preview
End within 7 days: Spring sale
```

Each call is one SQL query. In memory, `UpcomingChanges` calculates the exact moment each campaign changes, soonest first:

```csharp
List<Campaign> campaigns = await dbContext.Campaigns.ToListAsync();

foreach (UpcomingChange<Campaign> change in campaigns.UpcomingChanges(live, TimeSpan.FromDays(7)))
{
    string what = change.Change.BecomesSatisfied ? "goes live" : "ends";
    Console.WriteLine($"{change.Item.Name} {what} at {change.Change.At:yyyy-MM-dd HH:mm}");
}
```

```text
Spring sale ends at 2026-03-12 00:00
Summer preview goes live at 2026-03-14 09:00
```

`Ramadan offers` is not listed because it ends after the seven-day window. `Clearance` is paused, so its dates do not matter.

**Where to go from here**

- Store `DateTime` values in UTC. `InThePast` and `InTheFuture` compare with the current UTC time. See [Dates and times](../conditions/dates-and-times.md).
- Read more in [Time travel](../explaining/time-travel.md).

## Is a specification the right tool?

You can pass a lambda directly to a repository or a `DbSet`, and for a condition used once that is perfectly fine. Specifications are worth it when a condition is:

- **Reused.** If "premium customer" appears in ten queries as a copied lambda, a new definition means ten edits. With a specification, it is one.
- **Combined.** Small rules can be joined into larger ones.
- **Meaningful to the business.** A name such as `PremiumCustomer` says more than the expression behind it.
- **Worth testing by itself.** A specification can be tested without a database. See [Testing](testing.md).

They are usually not worth it for:

- **Technical conditions** that nobody outside the code would name.
- **Reports.** Write the query directly with LINQ or SQL, or use a reporting tool. The shape and speed of the query matter more there than sharing rules.
