using Shouldly;

namespace Masterly.Specification.UnitTests;

public class SortTextParserCoverageTests
{
    // Two properties and two fields whose names differ only by case.
    private sealed class CaseClash(int upper, int lower, int upperCount, int lowerCount)
    {
        public int Rank { get; } = upper;

        public int rank { get; } = lower;

        public int Count = upperCount;

        public int count = lowerCount;
    }

    private static readonly List<CaseClash> Items =
    [
        new(upper: 1, lower: 3, upperCount: 30, lowerCount: 10),
        new(upper: 2, lower: 1, upperCount: 10, lowerCount: 30),
        new(upper: 3, lower: 2, upperCount: 20, lowerCount: 20)
    ];

    [Fact]
    public void OrderBy_Text_Should_Use_The_Exact_Spelling_When_Properties_Differ_Only_By_Case()
    {
        Spec.Query<CaseClash>().OrderBy("rank").Evaluate(Items).Select(i => i.Rank).ShouldBe([2, 3, 1]);
        Spec.Query<CaseClash>().OrderBy("Rank desc").Evaluate(Items).Select(i => i.Rank).ShouldBe([3, 2, 1]);
    }

    [Fact]
    public void OrderBy_Text_Should_Use_The_Exact_Spelling_When_Fields_Differ_Only_By_Case()
    {
        Spec.Query<CaseClash>().OrderBy("count").Evaluate(Items).Select(i => i.count).ShouldBe([10, 20, 30]);
        Spec.Query<CaseClash>().OrderBy("Count").Evaluate(Items).Select(i => i.Count).ShouldBe([10, 20, 30]);
    }

    [Fact]
    public void OrderBy_Text_Should_Reject_An_Ambiguous_Name_That_Matches_No_Exact_Spelling()
    {
        var exception = Should.Throw<ArgumentException>(() => Spec.Query<CaseClash>().OrderBy("RANK"));

        exception.ParamName.ShouldBe("ordering");
        exception.Message.ShouldStartWith("'RANK' is not a public property or field of CaseClash.");
    }
}
