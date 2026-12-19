using Xunit.v3;

[assembly: CollectionBehavior(typeof(Masterly.Specification.UnitTests.IsolatedTestCollectionFactory))]

namespace Masterly.Specification.UnitTests;

/// <summary>
/// One test collection per class, as xUnit does by default, except for the classes that cap the process-wide
/// thread pool, and those that hold a thread tens of thousands of frames deep for long (every garbage collection walks
/// that stack while it pauses the whole process): those run alone, after every parallel collection, so other tests
/// cannot hold the pool threads they need and are not slowed down by them. Classes that count the process's allocations
/// run alone too, so that other tests' allocations are not counted, and so do classes with a test bounded by wall-clock
/// time or by how soon a pool thread starts, which the parallel collections' load would otherwise make fail at random.
/// </summary>
public sealed class IsolatedTestCollectionFactory(IXunitTestAssembly testAssembly) : CollectionPerClassTestCollectionFactory(testAssembly)
{
    protected override IXunitTestCollection GetDefaultTestCollection(Type testClass) =>
        testClass == typeof(BreakItP3LogicP2FixesTests) || testClass == typeof(BreakItP4PoolCompileTests)
            || testClass == typeof(BreakItP5CappedPoolTests) || testClass == typeof(BreakItP6CappedPoolDeepConditionTests)
            || testClass == typeof(BreakItP6TraceIteratorTests) || testClass == typeof(BreakItP6TraceRenderForeignThreadTests)
            || testClass == typeof(BreakItFollowupLogicAllocationTests)
            || testClass == typeof(BreakItP6ComposeFoldTests) || testClass == typeof(PerformanceCoverageTests)
            || testClass == typeof(BreakItFollowup2LogicDeepCompileTests) || testClass == typeof(BreakItFollowup2LogicPartitionedCompileTests)
            || testClass == typeof(BreakItFollowup2CompositionComposeReadTests) || testClass == typeof(BreakItFollowup2CompositionComposeFieldChainTests)
            || testClass == typeof(BreakItFollowup2CompositionComposeStackTests) || testClass == typeof(BreakItTimeTravelTests)
            || testClass == typeof(BreakItP3FixCoverageComposeTests) || testClass == typeof(BreakItP7FixCoverageNestedClockComparisonTests)
            || testClass == typeof(BreakItP7FixCoverageWhatIfDeepInterpretTests) || testClass == typeof(BreakItP7FixCoverageTraceDeepInterpretTests)
            || testClass == typeof(BreakItP5ScorecardGuardTests) || testClass == typeof(UnoptimizedFrameworkCodeTests)
            ? new XunitTestCollection(TestAssembly, null, true, "Test collection for " + testClass.FullName + " (isolated)")
            : base.GetDefaultTestCollection(testClass);
}
