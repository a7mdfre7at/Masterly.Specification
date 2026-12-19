using Microsoft.Data.Sqlite;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// A SQLite database that lives in memory for as long as its connection stays open, seeded with a
/// small shop. Each test class gets its own.
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDatabase()
    {
        _connection.Open();

        using ShopContext context = CreateContext();
        context.Database.EnsureCreated();
        context.AddRange(Seed());
        context.SaveChanges();
    }

    public ShopContext CreateContext() =>
        new(new DbContextOptionsBuilder<ShopContext>().UseSqlite(_connection).Options);

    public void Dispose() => _connection.Dispose();

    // Ids are 1 to 6 in this order. Zed is soft-deleted, so only five customers are normally visible.
    private static Customer[] Seed() =>
    [
        new()
        {
            Name = "Alice", Email = "alice@example.com", Age = 34, IsActive = true, Tier = Tier.Gold,
            JoinedAt = new DateTime(2024, 1, 10),
            Orders =
            [
                new() { Total = 120.5, Items = [new() { Sku = "SKU-1", Quantity = 2 }, new() { Sku = "SKU-2", Quantity = 1 }] },
                new() { Total = 15, Items = [new() { Sku = "SKU-3", Quantity = 5 }] }
            ]
        },
        new()
        {
            Name = "Bob", Email = "bob@example.com", Age = 17, IsActive = true, Tier = Tier.Standard,
            JoinedAt = new DateTime(2025, 3, 1),
            Orders = [new() { Total = 60, Items = [new() { Sku = "SKU-1", Quantity = 1 }] }]
        },
        new()
        {
            Name = "Carol", Email = null, Age = 52, IsActive = false, Tier = Tier.Gold,
            JoinedAt = new DateTime(2023, 6, 20)
        },
        new()
        {
            Name = "100% Dave", Email = "dave_x@example.com", Age = 41, IsActive = true, Tier = Tier.Standard,
            JoinedAt = new DateTime(2025, 11, 5),
            Orders = [new() { Total = 300, Items = [new() { Sku = "SKU-9", Quantity = 1 }] }]
        },
        new()
        {
            Name = "Eve", Email = "eve@sample.org", Age = 29, IsActive = true, Tier = Tier.Gold,
            JoinedAt = new DateTime(2026, 2, 14)
        },
        new()
        {
            Name = "Zed", Email = "zed@example.com", Age = 60, IsActive = true, IsDeleted = true, Tier = Tier.Standard,
            JoinedAt = new DateTime(2022, 9, 9)
        }
    ];
}
