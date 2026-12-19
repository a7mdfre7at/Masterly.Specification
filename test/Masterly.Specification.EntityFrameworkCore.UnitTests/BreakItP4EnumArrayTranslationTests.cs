using Xunit;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class BreakItP4EnumArrayTranslationTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose()
    {
        _database.Dispose();
    }

    [Fact]
    public void Control_Entity_Framework_Alone_Translates_An_Array_Of_Enums()
    {
        Tier[] tiers = [Tier.Gold];
        using ShopContext context = _database.CreateContext();

        context.Customers.Where(c => tiers.Contains(c.Tier)).Select(c => c.Name).ToList().Order().ShouldBe(["Alice", "Carol", "Eve"]);
    }

    [Fact]
    public void Control_Entity_Framework_Alone_Translates_An_Array_Of_Nullables()
    {
        int?[] ages = [34, 17];
        using ShopContext context = _database.CreateContext();

        context.Customers.Where(c => ages.Contains(c.Age)).Select(c => c.Name).ToList().Order().ShouldBe(["Alice", "Bob"]);
    }

    [Fact]
    public void A_Specification_Over_An_Array_Of_Enums_Should_Translate()
    {
        Tier[] tiers = [Tier.Gold];
        using ShopContext context = _database.CreateContext();

        context.Customers.Where(Spec.Where<Customer>(c => tiers.Contains(c.Tier))).Select(c => c.Name).ToList().Order()
            .ShouldBe(["Alice", "Carol", "Eve"]);
    }

    [Fact]
    public void A_Specification_Over_An_Array_Of_Nullables_Should_Translate()
    {
        int?[] ages = [34, 17];
        using ShopContext context = _database.CreateContext();

        context.Customers.Where(Spec.Where<Customer>(c => ages.Contains(c.Age))).Select(c => c.Name).ToList().Order()
            .ShouldBe(["Alice", "Bob"]);
    }
}
