---
title: "Installation"
description: "Install the packages, and check which .NET and C# versions they need."
---

## Packages

| Package | Install it for | Depends on |
|---|---|---|
| `Masterly.Specification` | Everything that does not touch Entity Framework Core | `Ardalis.GuardClauses` |
| `Masterly.Specification.EntityFrameworkCore` | Running query specifications on a `DbSet`, and repositories over a `DbContext` | `Masterly.Specification`, `Microsoft.EntityFrameworkCore.Relational` |

```bash
dotnet add package Masterly.Specification
dotnet add package Masterly.Specification.EntityFrameworkCore
```

Both packages are released together with the same version number. The Entity Framework Core package brings the core package with it.

## Supported frameworks

| Your project targets | Entity Framework Core version used |
|---|---|
| .NET 8 | 8 |
| .NET 10 | 10 |
| .NET 11 | 11 |

A .NET 9 project uses the .NET 8 build. Projects on .NET Standard 2.1 or older runtimes can stay on version 2.x of the core package.

A plain specification is only an expression, so it works with Entity Framework Core, or any other LINQ provider, without the second package: `db.Customers.Where(specification)`.

## C# version

You can use the library from any C# version that your .NET version supports. Three conveniences need a newer compiler in *your* project:

| Feature | Needs | Without it |
|---|---|---|
| `&`, `\|`, `^` and `!` on variables typed `ISpecification<T>` | C# 14 | Use `And()`, `Or()`, `Xor()` and `Not()`, or call `AsSpecification()` first |
| `queryable[specification]` | C# 15 | Use `queryable.Where(specification)` |
| A `switch` over `PageRequest` that the compiler knows is complete | C# 15 | Add a default arm |

The operators always work on variables typed as a class that derives from `Specification<T>`.

## Namespaces

Each package has a single namespace, whatever the feature:

```csharp
using Masterly.Specification;
using Masterly.Specification.EntityFrameworkCore;
```

The public API is annotated for nullable reference types, and both packages include XML documentation, so descriptions appear in your editor.

## Next

Follow the [quick start](./quick-start.md). If you are moving from an earlier version, read [Upgrading from 2.x](../reference/upgrading-from-2x.md).
