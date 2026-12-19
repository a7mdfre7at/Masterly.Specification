using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP2FixCoverageFilterLimitsTests
{
    // FilterCompiler.MaxPathSegments, which is internal.
    private const int MaxPathSegments = 32;

    private sealed class Node
    {
        public int Value { get; init; }
        public Node? Parent { get; init; }
    }

    [Fact]
    public void A_Path_Longer_Than_The_Limit_Should_Be_Rejected()
    {
        string path = string.Concat(Enumerable.Repeat("Parent.", MaxPathSegments)) + "Value";

        Should.Throw<SpecificationParseException>(() => Spec.Parse<Node>(path + " = 1"));
    }

    [Fact]
    public void A_Path_At_The_Limit_Should_Be_Accepted()
    {
        string path = string.Concat(Enumerable.Repeat("Parent.", MaxPathSegments - 1)) + "Value";

        Spec.Parse<Node>(path + " = 1").ShouldNotBeNull();
    }

    [Fact]
    public void A_Long_Flat_Group_Should_Keep_Every_Term_In_Order()
    {
        Node[] nodes = [.. Enumerable.Range(0, 10).Select(i => new Node { Value = i })];
        string filter = string.Join(" || ", new[] { 1, 3, 4, 6, 8 }.Select(i => $"Value = {i}"));

        nodes.AsQueryable().Where(Spec.Parse<Node>(filter).ToExpression()).Select(n => n.Value)
            .ShouldBe([1, 3, 4, 6, 8]);
    }
}
