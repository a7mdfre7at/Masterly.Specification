![Masterly.Specification: Say it once. Query anywhere.](https://raw.githubusercontent.com/a7mdfre7at/Masterly.Specification/master/assets/brand/banner.png)

# Masterly.Specification.EntityFrameworkCore

Entity Framework Core support for [Masterly.Specification](https://www.nuget.org/packages/Masterly.Specification).

A `QuerySpecification<T>` describes a whole query as one reusable object: filter, `LIKE` search, includes, ordering, paging, tracking and projection. This package applies it to a `DbSet`.

```csharp
using Masterly.Specification;
using Masterly.Specification.EntityFrameworkCore;

public class ActiveCustomers : QuerySpecification<Customer>
{
    public ActiveCustomers(string? search, int page)
    {
        Where(c => c.IsActive);
        SearchFor(search, c => c.Name, c => c.Email);
        Include(c => c.Orders).ThenInclude(o => o.Items);
        OrderBy(c => c.Name);
        Page(page, 20);
        AsNoTracking();
    }
}

// Straight on a DbSet
List<Customer> customers = await db.Customers.ToListAsync(new ActiveCustomers("smith", 1));
PagedResult<Customer> page = await db.Customers.ToPagedResultAsync(new ActiveCustomers(null, 2));
IQueryable<Customer> query = db.Customers.WithSpecification(new ActiveCustomers(null, 1));

// Or through IRepository<T> and IReadRepository<T>, registered for every entity type
services.AddRepositories<AppDbContext>();

// Or with a fresh context per operation, for Blazor Server and background services
services.AddContextFactoryRepositories<AppDbContext>();
```

Targets .NET 8, .NET 10 and .NET 11, each built against the matching Entity Framework Core release.

See the [documentation](https://a7mdfre7at.github.io/Masterly.Specification/docs/querying/entity-framework-core) for everything a query specification can express.
