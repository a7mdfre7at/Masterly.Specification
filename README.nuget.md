![Masterly.Specification: Say it once. Query anywhere.](https://raw.githubusercontent.com/a7mdfre7at/Masterly.Specification/master/assets/brand/banner.png)

# Masterly.Specification

Specification Pattern is used to define **named, reusable, combinable and testable filters** for entities and other objects.

Specifications compose into a single LINQ expression that Entity Framework and other query providers can translate, and the same objects can also:

- explain why an object passed or failed, with the values each condition saw
- say what an object would have to change to pass, and find the items one change from qualifying
- travel in time: evaluate a rule at any moment, query what is about to start or stop matching it, and compute when an object's outcome changes
- enforce policies and report every violation
- score and rank objects by weighted criteria
- be defined at run time from text or JSON, and serialized back
- be analysed for contradictions, redundancy and equivalence
- describe whole queries (search, includes, ordering, paging, projection) and run them through repositories

A condition is a `Specification<T>`. A whole query is a `QuerySpecification<T>`:

```csharp
using System.Linq.Expressions;
using Masterly.Specification;

public class ActiveCustomer : Specification<Customer>
{
    public override Expression<Func<Customer, bool>> ToExpression() => c => c.IsActive;
}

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
```

Read more about [query specifications](https://a7mdfre7at.github.io/Masterly.Specification/docs/querying/query-specifications), or see [how it maps to Ardalis.Specification](https://a7mdfre7at.github.io/Masterly.Specification/docs/querying/from-ardalis) if you know that library.

Targets .NET 8, .NET 10 and .NET 11. For Entity Framework Core, add [Masterly.Specification.EntityFrameworkCore](https://www.nuget.org/packages/Masterly.Specification.EntityFrameworkCore).

Read the [documentation](https://a7mdfre7at.github.io/Masterly.Specification/), starting with the [quick start](https://a7mdfre7at.github.io/Masterly.Specification/docs/getting-started/quick-start).
