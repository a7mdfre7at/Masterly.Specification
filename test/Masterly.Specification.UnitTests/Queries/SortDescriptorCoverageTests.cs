using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SortDescriptorCoverageTests
{
    private sealed record Product(string Name, decimal Price);

    [Fact]
    public void ToString_Should_Mark_Only_Descending_Keys()
    {
        var query = Spec.Query<Product>().OrderBy(p => p.Name).ThenByDescending(p => p.Price);

        query.Orderings.Select(o => o.ToString()).ShouldBe(["Name", "Price DESC"]);
        query.Orderings.Select(o => o.Descending).ShouldBe([false, true]);
    }
}
