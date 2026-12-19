using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP3FixCoverageDecompilerCollectionTests
{
    private sealed class Item
    {
        public string Name { get; init; } = "";
    }

    private static readonly Item Match = new() { Name = "a" };

    [Fact]
    public void Collections_Known_To_Use_Default_Equality_Should_Be_Read_As_Lists()
    {
        ReadOnlyCollection<string> readOnly = new List<string> { "a" }.AsReadOnly();
        ImmutableArray<string> immutableArray = ["a"];
        ImmutableList<string> immutableList = ["a"];
        FrozenSet<string> frozen = new[] { "a" }.ToFrozenSet();

        Spec.Where<Item>(i => readOnly.Contains(i.Name)).ToFilterRule().ToSpecification<Item>().IsSatisfiedBy(Match).ShouldBeTrue();
        Spec.Where<Item>(i => immutableArray.Contains(i.Name)).ToFilterRule().ToSpecification<Item>().IsSatisfiedBy(Match).ShouldBeTrue();
        Spec.Where<Item>(i => immutableList.Contains(i.Name)).ToFilterRule().ToSpecification<Item>().IsSatisfiedBy(Match).ShouldBeTrue();
        Spec.Where<Item>(i => frozen.Contains(i.Name)).ToFilterRule().ToSpecification<Item>().IsSatisfiedBy(Match).ShouldBeTrue();
    }

    [Fact]
    public void A_Frozen_Set_With_Its_Own_Comparer_Should_Be_Refused()
    {
        FrozenSet<string> names = new[] { "A" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

        Should.Throw<NotSupportedException>(() => Spec.Where<Item>(i => names.Contains(i.Name)).ToFilterRule());
    }
}
