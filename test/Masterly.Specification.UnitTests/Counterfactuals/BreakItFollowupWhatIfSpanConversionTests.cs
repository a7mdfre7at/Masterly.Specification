using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it follow-up FW4 (what-if Low F8, pass 6): two members converted to spans by a user-defined
// conversion (ArraySegment<int> to ReadOnlySpan<int>) in a hand-written MemoryExtensions call.
public class BreakItFollowupWhatIfSpanConversionTests
{
    private sealed class Packet
    {
        public int Id { get; set; }
        public ArraySegment<int> Head { get; set; }
        public ArraySegment<int> Expected { get; set; }
    }

    [Fact]
    public void HowToSatisfy_Should_Not_Throw_For_Two_ArraySegment_Members_Compared_As_Spans()
    {
        ISpecification<Packet> rule = Spec.Where<Packet>(p => MemoryExtensions.SequenceEqual<int>(p.Head, p.Expected))
            .And(Spec.Where<Packet>(p => p.Id > 9));
        Packet packet = new() { Id = 3, Head = new ArraySegment<int>([1, 2]), Expected = new ArraySegment<int>([1, 2]) };

        CounterfactualResult result = rule.HowToSatisfy(packet);

        result.Best.ShouldNotBeNull();
        result.Best.ToString().ShouldBe("Id: 3 -> 10");
    }

    [Fact]
    public void HowToSatisfy_Should_Offer_The_Other_Member_For_Two_ArraySegment_Members_Compared_As_Spans()
    {
        ISpecification<Packet> rule = Spec.Where<Packet>(p => MemoryExtensions.SequenceEqual<int>(p.Head, p.Expected));
        ArraySegment<int> expected = new([1, 2]);
        Packet packet = new() { Id = 3, Head = new ArraySegment<int>([3]), Expected = expected };

        CounterfactualResult result = rule.HowToSatisfy(packet, o => o.Freeze(p => p.Expected));

        result.Best.ShouldNotBeNull();
        result.Best.Changes.ShouldHaveSingleItem().To.ShouldBe(expected);
    }
}
