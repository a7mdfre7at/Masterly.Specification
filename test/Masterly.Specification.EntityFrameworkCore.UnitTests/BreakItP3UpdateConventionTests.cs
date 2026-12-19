namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

/// <summary>
/// Break-it pass 3: UpdateAsync over an owned collection mapped purely by convention (OwnsMany with
/// nothing else), whose key is the owner's key plus a generated shadow Id. A failing test is a defect.
/// </summary>
public sealed class BreakItP3UpdateConventionTests
{
    private readonly DbContextOptions<CartContext> _options =
        new DbContextOptionsBuilder<CartContext>().UseInMemoryDatabase($"breakit_p3_query_p2_fixes_a_{Guid.NewGuid():N}").Options;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Factory(DbContextOptions<CartContext> options) : IDbContextFactory<CartContext>
    {
        public CartContext CreateDbContext() => new(options);
    }

    private sealed class FactoryRepository<T>(IDbContextFactory<CartContext> factory) : ContextFactoryRepositoryBase<T, CartContext>(factory)
        where T : class;

    [Fact]
    public async Task Factory_UpdateAsync_Should_Not_Duplicate_The_Items_Of_An_Owned_Collection_Mapped_By_Convention()
    {
        FactoryRepository<Cart> carts = new(new Factory(_options));
        await carts.AddAsync(new Cart { Id = 1, Name = "First", Items = [new Item { Sku = "A" }, new Item { Sku = "B" }] }, Ct);

        Cart cart = (await carts.GetByIdAsync(1, Ct)).ShouldNotBeNull();
        cart.Items.Count.ShouldBe(2);

        cart.Name = "Renamed";
        await carts.UpdateAsync(cart, Ct);

        Cart saved = (await carts.GetByIdAsync(1, Ct)).ShouldNotBeNull();
        saved.Name.ShouldBe("Renamed");
        saved.Items.Select(i => i.Sku).Order().ShouldBe(["A", "B"]);
    }

    public sealed class Item
    {
        public string Sku { get; set; } = "";
    }

    public sealed class Cart
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";

        public List<Item> Items { get; set; } = [];
    }

    public sealed class CartContext(DbContextOptions<CartContext> options) : DbContext(options)
    {
        public DbSet<Cart> Carts => Set<Cart>();

        protected override void OnModelCreating(ModelBuilder modelBuilder) =>
            modelBuilder.Entity<Cart>(cart =>
            {
                cart.Property(c => c.Id).ValueGeneratedNever();
                cart.OwnsMany(c => c.Items);
            });
    }
}
