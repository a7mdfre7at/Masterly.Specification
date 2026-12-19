<p align="center">
  <a href="https://a7mdfre7at.github.io/Masterly.Specification/">
    <img src="assets/brand/banner.png" alt="Masterly.Specification: Say it once. Query anywhere." width="100%">
  </a>
</p>

[![NuGet](https://img.shields.io/nuget/v/Masterly.Specification?style=flat-square)](https://www.nuget.org/packages/Masterly.Specification) [![NuGet downloads](https://img.shields.io/nuget/dt/Masterly.Specification?style=flat-square)](https://www.nuget.org/packages/Masterly.Specification) [![License](https://img.shields.io/github/license/a7mdfre7at/Masterly.Specification?style=flat-square)](LICENSE.txt) [![Build](https://github.com/a7mdfre7at/Masterly.Specification/actions/workflows/build.yml/badge.svg?branch=master)](https://github.com/a7mdfre7at/Masterly.Specification/actions/workflows/build.yml) [![CodeQL Analysis](https://github.com/a7mdfre7at/Masterly.Specification/actions/workflows/codeql-analysis.yml/badge.svg?branch=master)](https://github.com/a7mdfre7at/Masterly.Specification/actions/workflows/codeql-analysis.yml) [![Docs](https://img.shields.io/badge/docs-github.io-0b7a5f?style=flat-square)](https://a7mdfre7at.github.io/Masterly.Specification/)

# Masterly.Specification

The specification pattern for .NET. Write each condition once, as a small named object. Combine conditions into bigger ones, then use the same object to check an instance in memory, query the database, and explain the answer.

**Full documentation: [a7mdfre7at.github.io/Masterly.Specification](https://a7mdfre7at.github.io/Masterly.Specification/)**, or read it [here in the repository](docs/README.md).

## Installation

```bash
dotnet add package Masterly.Specification
dotnet add package Masterly.Specification.EntityFrameworkCore   # for Entity Framework Core
```

Both packages target .NET 8, .NET 10 and .NET 11. See [Installation](docs/getting-started/installation.md) for the details.

## Quick start

Define rules as classes, or inline from a lambda:

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

public class ActiveCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsActive;
}

Specification<Customer> isActive = new ActiveCustomer();
ISpecification<Customer> isPremium = Spec.Where<Customer>(c => c.IsPremium).Named("Premium");

ISpecification<Customer> canPreorder = isActive.And(isPremium);
```

Check one object, or query the database with the same rule:

```csharp
bool allowed = canPreorder.IsSatisfiedBy(customer);

List<Customer> customers = await db.Customers.Where(canPreorder).ToListAsync();
```

Put a whole query in a class, with its includes, ordering and paging:

```csharp
public class ActiveCustomers : QuerySpecification<Customer>
{
    public ActiveCustomers(int page)
    {
        Where(new ActiveCustomer());
        Include(c => c.Orders);
        OrderBy(c => c.Name);
        Page(page, 20);
    }
}

// ToListAsync(specification) comes from Masterly.Specification.EntityFrameworkCore
List<Customer> firstPage = await db.Customers.ToListAsync(new ActiveCustomers(page: 1));
```

A `Specification<T>` is one condition and a `QuerySpecification<T>` is a whole query. If you know Ardalis.Specification, read [how the two libraries map](docs/querying/from-ardalis.md).

Ask why a customer does not qualify, and what would change that:

```csharp
Console.WriteLine(canPreorder.Trace(customer));
Console.WriteLine(canPreorder.HowToSatisfy(customer));
```

```text
[FAIL] AND
|-- [PASS] ActiveCustomer: IsActive  (IsActive = true)
`-- [FAIL] Premium: IsPremium  (IsPremium = false)
- IsPremium: false -> true
```

Continue with the [quick start guide](docs/getting-started/quick-start.md).

## What you can do

**Write and combine rules**

- Combine with `And`, `Or`, `Not`, `Xor`, `Implies` and more, or with the operators `&`, `|`, `^` and `!`. See [Combining specifications](docs/core/combining.md).
- Require all, any, none, at least or exactly *n* of a list of rules. See [Counting](docs/core/counting.md).
- Use ready-made conditions for [properties](docs/conditions/properties.md), [dates and times](docs/conditions/dates-and-times.md) and [related objects](docs/conditions/related-objects.md).
- Apply a rule only when a [condition](docs/conditions/conditional.md) holds, or give it an [input](docs/conditions/parameterized.md) such as the current tenant.

**Understand rules**

- See which condition failed, with the values it read. See [Tracing](docs/explaining/tracing.md).
- Find the smallest change that would make an object pass. See [Counterfactuals](docs/explaining/counterfactuals.md).
- Evaluate a rule at another moment, or find out when its answer changes. See [Time travel](docs/explaining/time-travel.md).
- Detect rules that can never be true, are redundant, or mean the same. See [Logic analysis](docs/explaining/logic-analysis.md).
- Turn a rule into readable text or a diagram. See [Describing and visualizing](docs/explaining/describing.md).

**Put rules to work**

- Report every violation with a code, a message and a severity. See [Policies](docs/rules/policies.md).
- Score and rank objects by weighted criteria, in memory or in the database. See [Scorecards](docs/rules/scorecards.md).
- Await checks that call other services. See [Async specifications](docs/rules/async.md).
- Read filters from [text](docs/dynamic/text-filters.md) or [JSON](docs/dynamic/json-rules.md), and [write them back](docs/dynamic/serializing.md).

**Query data**

- Describe a whole query as one object, fluently or as a class: filter, search, includes, ordering, paging and projection. See [Query specifications](docs/querying/query-specifications.md).
- Page by offset or by key. See [Paging](docs/querying/paging.md).
- Run queries on a `DbSet` or through a repository. See [Entity Framework Core](docs/querying/entity-framework-core.md) and [Repositories](docs/querying/repositories.md).

More: [complete examples](docs/guides/examples.md), [testing your rules](docs/guides/testing.md), [troubleshooting](docs/guides/troubleshooting.md), [API reference](docs/reference/api-core.md), [upgrading from 2.x](docs/reference/upgrading-from-2x.md).

## Contributing

Bug reports and ideas are welcome in [Issues](https://github.com/a7mdfre7at/Masterly.Specification/issues). To build the code you need the .NET 11 SDK; [How it works](docs/reference/how-it-works.md) explains the design. If the library helps you, a star on the repository helps others find it.

## Credits

The core idea follows the specification pattern of the [ASP.NET Boilerplate](https://aspnetboilerplate.com/) framework.

## License

[MIT](LICENSE.txt)
