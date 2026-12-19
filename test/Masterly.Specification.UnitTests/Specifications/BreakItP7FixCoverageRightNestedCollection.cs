namespace Masterly.Specification.UnitTests;

/// <summary>Runs the right-nested chain timing tests alone: they are bounded by wall-clock time, which the parallel collections' load would otherwise make fail at random.</summary>
[CollectionDefinition("BreakItP7FixCoverageRightNested", DisableParallelization = true)]
public sealed class BreakItP7FixCoverageRightNestedCollection;
