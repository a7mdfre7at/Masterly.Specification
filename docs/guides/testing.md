---
title: "Testing"
description: "Test specifications in memory, with a fixed clock, with an in-memory repository and against SQLite, and prove properties of your rules."
---

A specification is a small object without dependencies, so most tests need only an object and an assertion. This page shows what to test and how. The samples use xUnit, but any framework works.

The examples test these rules:

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int Age { get; set; }
    public decimal Balance { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AdultCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.Age >= 18;
}

public static class CustomerRules
{
    public static ISpecification<Customer> Premium { get; } =
        new AdultCustomer().And(Spec.Where<Customer>(c => c.IsActive && c.Balance >= 1000m));

    public static ISpecification<Customer> New(TimeProvider clock) =>
        Temporal<Customer>.For(c => c.CreatedAt, clock).WithinLastDays(30);
}
```

## Test the outcome

Test each rule on both sides of its boundary:

```csharp
public class AdultCustomerTests
{
    [Theory]
    [InlineData(17, false)]
    [InlineData(18, true)]
    [InlineData(19, true)]
    public void Adult_Should_Start_At_18(int age, bool expected)
    {
        Customer customer = new() { Age = age };

        Assert.Equal(expected, new AdultCustomer().IsSatisfiedBy(customer));
    }
}
```

When a test of a larger rule fails, a [trace](../explaining/tracing.md) tells you which condition is responsible. Pass it as the assertion message:

```csharp
public class PremiumTests
{
    [Fact]
    public void An_Active_Adult_With_Balance_Should_Be_Premium()
    {
        Customer customer = new() { Age = 30, IsActive = true, Balance = 1000m };

        Assert.True(CustomerRules.Premium.IsSatisfiedBy(customer), CustomerRules.Premium.Trace(customer).ToString());
    }
}
```

`CustomerRules.Premium.EnsureSatisfiedBy(customer)` is a shorter form. It throws with the reasons, which fails the test.

## Test both paths

A specification is used in two ways. `IsSatisfiedBy` checks one object, and `ToExpression()` goes into queries. When a class implements only `ToExpression()`, both use the same expression. Test the two against each other when a class overrides `IsSatisfiedBy`, or when you want one test to cover filtering as well:

```csharp
public class BothPathsTests
{
    private static readonly Customer[] Customers =
    [
        new() { Id = 1, Name = "Ann", Age = 30, IsActive = true, Balance = 5000m },
        new() { Id = 2, Name = "Ben", Age = 17, IsActive = true, Balance = 5000m },
        new() { Id = 3, Name = "Cid", Age = 45, IsActive = false, Balance = 5000m },
        new() { Id = 4, Name = "Dee", Age = 45, IsActive = true, Balance = 999m }
    ];

    [Fact]
    public void Both_Paths_Should_Agree()
    {
        ISpecification<Customer> premium = CustomerRules.Premium;

        List<int> oneByOne = Customers.Where(premium.IsSatisfiedBy).Select(c => c.Id).ToList();
        List<int> asQuery = Customers.AsQueryable().Where(premium.ToExpression()).Select(c => c.Id).ToList();

        Assert.Equal([1], oneByOne);
        Assert.Equal(oneByOne, asQuery);
    }
}
```

This runs the expression with LINQ to Objects. It does not prove that a database can translate it. For that, see [Test the SQL translation](#test-the-sql-translation).

## Control the clock

Never let a test depend on today's date. Write rules so that they accept a `TimeProvider`, and pass a fixed one. `FakeTimeProvider` comes from the `Microsoft.Extensions.TimeProvider.Testing` package:

```csharp
using Microsoft.Extensions.Time.Testing;

public class NewCustomerTests
{
    [Fact]
    public void A_Customer_Should_Stop_Being_New_After_30_Days()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero));
        ISpecification<Customer> isNew = CustomerRules.New(clock);
        Customer customer = new() { CreatedAt = new DateTime(2026, 3, 20) };

        Assert.True(isNew.IsSatisfiedBy(customer));

        clock.Advance(TimeSpan.FromDays(30));

        Assert.False(isNew.IsSatisfiedBy(customer));
    }
}
```

A rule that reads `DateTime.UtcNow` in its lambda has no parameter for a clock. Use [`AsOf`](../explaining/time-travel.md) to test it at a fixed moment:

```csharp
public class HardWiredClockTests
{
    [Fact]
    public void AsOf_Should_Replace_The_System_Clock()
    {
        ISpecification<Customer> created = Spec.Where<Customer>(c => c.CreatedAt <= DateTime.UtcNow);
        Customer customer = new() { CreatedAt = new DateTime(2026, 3, 20) };

        Assert.False(created.AsOf(new DateTimeOffset(2026, 3, 19, 0, 0, 0, TimeSpan.Zero)).IsSatisfiedBy(customer));
        Assert.True(created.AsOf(new DateTimeOffset(2026, 3, 20, 0, 0, 0, TimeSpan.Zero)).IsSatisfiedBy(customer));
    }
}
```

`Timeline` covers a whole period at once, and gives the exact moments at which the outcome changes.

## Test code that uses a repository

`InMemoryRepository<T>` implements `IRepository<T>` and `IReadRepository<T>` over a list. Use it in place of the database when you test a service. It applies the filter, ordering, paging and projection of a [query specification](../querying/query-specifications.md):

```csharp
public class CustomerReport(IReadRepository<Customer> customers)
{
    public async Task<List<string>> TopNamesAsync(int count) =>
        await customers.ListAsync(Spec.Query<Customer>()
            .Where(CustomerRules.Premium)
            .OrderByDescending(c => c.Balance)
            .Take(count)
            .Select(c => c.Name));
}

public class CustomerReportTests
{
    [Fact]
    public async Task Report_Should_List_The_Richest_Premium_Customers()
    {
        InMemoryRepository<Customer> repository = new(
        [
            new() { Id = 1, Name = "Ann", Age = 30, IsActive = true, Balance = 2000m },
            new() { Id = 2, Name = "Ben", Age = 40, IsActive = true, Balance = 9000m },
            new() { Id = 3, Name = "Cid", Age = 12, IsActive = true, Balance = 9999m }
        ]);

        List<string> names = await new CustomerReport(repository).TopNamesAsync(2);

        Assert.Equal(["Ben", "Ann"], names);
    }
}
```

- Entities are held by reference. Includes, tracking and other database options are ignored.
- `GetByIdAsync` uses a public `Id` property. Pass a key selector as the second constructor argument when there is none.
- It does not prove that a query translates to SQL, and it does not check database constraints.

## Test the SQL translation

Some expressions are valid C# but cannot become SQL, such as a call to your own method. Only a real provider can tell. SQLite in memory is fast enough for unit tests. It needs the `Microsoft.EntityFrameworkCore.Sqlite` package:

```csharp
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

public class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
}

public sealed class TranslationTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly ShopContext _db;

    public TranslationTests()
    {
        _connection.Open(); // the database lives as long as this connection
        _db = new ShopContext(new DbContextOptionsBuilder<ShopContext>().UseSqlite(_connection).Options);
        _db.Database.EnsureCreated();
        _db.AddRange(
            new Customer { Name = "Ann", Age = 30, IsActive = true, CreatedAt = new DateTime(2026, 3, 20) },
            new Customer { Name = "Ben", Age = 17, IsActive = true, CreatedAt = new DateTime(2025, 1, 1) });
        _db.SaveChanges();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Rules_Should_Translate()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero));

        List<string> names = await _db.Customers
            .Where(new AdultCustomer().And(CustomerRules.New(clock)))
            .Select(c => c.Name)
            .ToListAsync();

        Assert.Equal(["Ann"], names);
    }
}
```

Things to keep in mind:

- The `Microsoft.EntityFrameworkCore.InMemory` provider runs LINQ in memory and produces no SQL. It does not prove that a specification translates.
- SQLite is not your production database. For example, it cannot compare `DateTimeOffset` columns, while SQL Server can. Run a smaller set of tests against the real database when the two differ for your rules.
- `ToQueryString()` shows the SQL. Assert on results, and keep the SQL text for debugging, because it can change between Entity Framework Core versions.

## Prove properties of a rule

The analysis features answer questions that would otherwise take many test cases.

### A rule can match, and has no dead conditions

[`Analyze`](../explaining/logic-analysis.md) finds contradictions and conditions without effect. `Entails` proves that one rule includes another:

```csharp
public class RuleLogicTests
{
    [Fact]
    public void Premium_Should_Be_Sound()
    {
        SpecificationAnalysis analysis = CustomerRules.Premium.Analyze();

        Assert.True(analysis.IsContingent);
        Assert.Empty(analysis.RedundantConditions);
    }

    [Fact]
    public void Every_Premium_Customer_Should_Be_An_Adult()
    {
        Assert.True(CustomerRules.Premium.Entails(new AdultCustomer()));
    }
}
```

### A refactored rule means the same

Keep the old form in the test and compare with `IsEquivalentTo`:

```csharp
public class RefactoringTests
{
    [Fact]
    public void The_New_Form_Should_Mean_The_Same()
    {
        ISpecification<Customer> before = Spec.Where<Customer>(c => !(c.Age < 18 || !c.IsActive));
        ISpecification<Customer> after = Spec.Where<Customer>(c => c.IsActive && c.Age >= 18);

        Assert.True(before.IsEquivalentTo(after));
    }
}
```

`true` is a proof. `false` does not prove a difference: the two may be equal for a reason that lies in the values, not in the logic. Fix the clock with `AsOf` before you compare rules built with `Temporal<T>`.

### The boundary is where you think it is

[`HowToViolate`](../explaining/counterfactuals.md) returns the smallest changes that break a passing object. This test pins the exact thresholds of a rule. It fails when someone moves one or adds a condition:

```csharp
public class BoundaryTests
{
    [Fact]
    public void Premium_Should_Break_Just_Below_Its_Thresholds()
    {
        Customer customer = new() { Age = 18, IsActive = true, Balance = 1000m };

        CounterfactualResult result = CustomerRules.Premium.HowToViolate(customer);

        Assert.Equal(
            ["Age: 18 -> 17", "Balance: 1000 -> 999", "IsActive: true -> false"],
            result.Alternatives.Select(a => a.ToString()).Order());
    }
}
```

### The description has not changed

If the text of a rule ends up on a screen or in documentation, compare it with a stored text. Every change to the rule then shows up in review:

```csharp
public class DescriptionTests
{
    [Fact]
    public void Premium_Should_Read_As_Documented()
    {
        Assert.Equal("AdultCustomer AND IsActive AND Balance >= 1000", CustomerRules.Premium.Describe());
    }
}
```

## What to test where

| Question | Tool | Needs a database |
|---|---|---|
| Does the rule accept and reject the right objects? | `IsSatisfiedBy` | no |
| Does the filter give the same answer? | `ToExpression()` over `AsQueryable()` | no |
| Does it depend on time correctly? | `FakeTimeProvider`, `AsOf`, `Timeline` | no |
| Does my service use the right query? | `InMemoryRepository<T>` | no |
| Does it translate to SQL? | SQLite, or the production database | yes |
| Can it match at all? Is a condition dead? | `Analyze` | no |
| Does the refactored rule mean the same? | `IsEquivalentTo` | no |
| Where exactly is the boundary? | `HowToViolate` | no |

## See also

- [Evaluating](../core/evaluating.md)
- [Tracing](../explaining/tracing.md)
- [Repositories](../querying/repositories.md)
- [Entity Framework Core](../querying/entity-framework-core.md)
