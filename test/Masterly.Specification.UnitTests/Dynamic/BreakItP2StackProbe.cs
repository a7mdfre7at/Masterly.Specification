using System.Diagnostics;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 2, dynamic-filters, finding BI2-3. A stack overflow cannot be caught, so the hostile
/// filter is parsed in a child process (this same test executable, running only <see cref="Probe"/>)
/// and the parent asserts on how the child ended.
/// </summary>
public class BreakItP2StackProbe
{
    public sealed class Node
    {
        public string? Name { get; init; }
        public bool Flag { get; init; }
        public Node? Parent { get; init; }
    }

    private const string ShapeVariable = "BI_P2_DYNAMIC_SHAPE";
    private const string CountVariable = "BI_P2_DYNAMIC_COUNT";
    private const string MarkerVariable = "BI_P2_DYNAMIC_MARKER";

    /// <summary>Does nothing unless the parent test below launched it.</summary>
    [Fact]
    public void Probe()
    {
        string? shape = Environment.GetEnvironmentVariable(ShapeVariable);
        if (string.IsNullOrEmpty(shape))
            return;

        int count = int.Parse(Environment.GetEnvironmentVariable(CountVariable)!);
        string marker = Environment.GetEnvironmentVariable(MarkerVariable)!;

        string input = shape switch
        {
            "text-or" => string.Join("||", Enumerable.Repeat("Flag", count)),
            "text-path" => string.Concat(Enumerable.Repeat("Parent.", count)) + "Flag",
            _ => "{\"logic\":\"or\",\"rules\":[" + string.Join(",", Enumerable.Repeat("{\"field\":\"Flag\",\"value\":true}", count)) + "]}"
        };

        File.WriteAllText(marker, $"started chars={input.Length}\n");

        string outcome;
        try
        {
            if (shape == "json")
                Spec.FromJson<Node>(input);
            else
                Spec.Parse<Node>(input);

            outcome = "accepted";
        }
        catch (SpecificationParseException exception)
        {
            outcome = "rejected: " + exception.Message;
        }

        File.AppendAllText(marker, "finished " + outcome + "\n");
    }

    [Theory]
    [InlineData("text-or", 1000)]      // control: 6 KB, expected to pass
    [InlineData("text-or", 30000)]     // Flag||Flag||...   180 KB of filter text
    [InlineData("json", 30000)]        // {"logic":"or","rules":[{...},{...},...]}   900 KB of JSON, nesting depth 3
    [InlineData("text-path", 100000)]  // Parent.Parent. ... .Flag   700 KB, one condition
    public void BI2_3_A_Long_Flat_Filter_Should_Be_Accepted_Or_Rejected_Not_Kill_The_Process(string shape, int count)
    {
        string marker = Path.Combine(Path.GetTempPath(), $"bi-p2-dynamic-filters-a-{shape}-{Guid.NewGuid():N}.txt");

        ProcessStartInfo start = new(Environment.ProcessPath!)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        // "dotnet Tests.dll" when the host is the shared one, the test executable otherwise.
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(BreakItP2StackProbe).Assembly.Location);

        start.ArgumentList.Add("-method");
        start.ArgumentList.Add(typeof(BreakItP2StackProbe).FullName + "." + nameof(Probe));
        start.Environment[ShapeVariable] = shape;
        start.Environment[CountVariable] = count.ToString();
        start.Environment[MarkerVariable] = marker;

        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Task<string> errors = child.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        child.WaitForExit(120000).ShouldBeTrue("the child did not finish in two minutes");

        string trace = File.Exists(marker) ? File.ReadAllText(marker).Replace("\n", " | ") : "(probe never started)";
        string firstError = errors.Result.Split('\n').Take(4).Aggregate("", (all, line) => all + line.Trim() + " / ");
        if (File.Exists(marker))
            File.Delete(marker);

        trace.ShouldContain("started", customMessage: output.Result);
        trace.ShouldContain("finished", customMessage: $"exit code 0x{child.ExitCode:X8}; marker: {trace}; stderr: {firstError}");
    }
}
