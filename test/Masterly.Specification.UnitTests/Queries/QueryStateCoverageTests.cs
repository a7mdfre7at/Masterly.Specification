using Shouldly;

namespace Masterly.Specification.UnitTests;

public class QueryStateCoverageTests
{
    private sealed class Order
    {
        public List<string> Lines { get; set; } = [];

        public string? Note { get; set; }
    }

    [Fact]
    public void Clone_Should_Keep_Path_Includes_And_Copy_Expression_Includes()
    {
        var original = Spec.Query<Order>().Include("Lines");
        original.Include(o => o.Note);

        var copy = original.Clone();
        original.Include("Customer");

        copy.Includes.Select(i => i.Path).ShouldBe(["Lines", "Note"]);
        copy.Includes[0].ShouldBeSameAs(original.Includes[0]);
        copy.Includes[1].ShouldNotBeSameAs(original.Includes[1]);
        original.Includes.Count.ShouldBe(3);
    }
}
