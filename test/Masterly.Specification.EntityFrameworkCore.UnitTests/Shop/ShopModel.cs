namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public enum Tier
{
    Standard,
    Gold
}

public class Customer
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Email { get; set; }
    public int Age { get; set; }
    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public Tier Tier { get; set; }
    public DateTime JoinedAt { get; set; }
    public List<Order> Orders { get; set; } = [];
}

public class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public double Total { get; set; }
    public List<OrderItem> Items { get; set; } = [];
}

public class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public string Sku { get; set; } = "";
    public int Quantity { get; set; }
}

public class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Soft delete: a deleted customer is invisible unless a query opts out of the filter.
        modelBuilder.Entity<Customer>().HasQueryFilter(customer => !customer.IsDeleted);
        modelBuilder.Entity<Order>().HasOne(order => order.Customer).WithMany(customer => customer.Orders).IsRequired(false);
    }
}
