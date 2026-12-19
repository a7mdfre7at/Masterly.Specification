using System.Diagnostics;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// The framework's expression compiler and interpreter take more stack per level of a tree while their code is not
/// optimized, and .NET decides when that is. These tests run the deepest expressions in a process that starts with no
/// precompiled code, where a stack sized for optimized code made them continue on the thread pool and hang while it was
/// busy. Each child process caps its own pool and has deadlines, so the class runs alone (IsolatedTestCollectionFactory).
/// </summary>
public class UnoptimizedFrameworkCodeTests
{
    [Theory]
    [InlineData(nameof(BreakItP7FixCoverageTraceDeepInterpretTests), false)]
    [InlineData(nameof(BreakItP7FixCoverageTraceDeepInterpretTests), true)]
    [InlineData(nameof(BreakItP7FixCoverageWhatIfDeepInterpretTests), false)]
    [InlineData(nameof(BreakItP7WhatIfVeryDeepOperandCappedPoolTests), false)]
    [InlineData(nameof(BreakItFollowup2WhatIfCappedPoolTests), true)]
    public async Task Deep_Expressions_Should_Not_Need_The_Thread_Pool_Before_The_Framework_Is_Optimized(string testClass, bool neverOptimized)
    {
        string assembly = typeof(UnoptimizedFrameworkCodeTests).Assembly.GetName().Name!;
        ProcessStartInfo start = new(Path.Combine(AppContext.BaseDirectory, assembly + (OperatingSystem.IsWindows() ? ".exe" : "")))
        {
            ArgumentList = { "-class", $"{typeof(UnoptimizedFrameworkCodeTests).Namespace}.{testClass}" },
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        start.Environment["DOTNET_ReadyToRun"] = "0";
        if (neverOptimized)
            start.Environment["DOTNET_JITMinOpts"] = "1";

        using Process process = Process.Start(start)!;
        string output = await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        process.ExitCode.ShouldBe(0, output);
        output.ShouldContain("Failed: 0");
        output.ShouldNotContain("Total: 0,");
    }
}
