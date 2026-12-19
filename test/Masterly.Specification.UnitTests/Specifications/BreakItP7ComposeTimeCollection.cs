namespace Masterly.Specification.UnitTests;

/// <summary>Runs the composing-time tests alone: they are bounded by wall-clock time, which the parallel collections' load would otherwise make fail at random.</summary>
[CollectionDefinition("BreakItP7ComposeTime", DisableParallelization = true)]
public sealed class BreakItP7ComposeTimeCollection;
