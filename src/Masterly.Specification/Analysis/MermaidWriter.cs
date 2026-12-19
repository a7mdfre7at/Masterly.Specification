using System.Text;

namespace Masterly.Specification;

/// <summary>
/// Writes Mermaid flowcharts for specification trees and traces.
/// </summary>
internal static class MermaidWriter
{
    internal static string Write(SpecificationNode root)
    {
        StringBuilder builder = new StringBuilder("flowchart TD").AppendLine();
        WriteNode(root, builder);
        return builder.ToString().TrimEnd();
    }

    internal static string Write(SpecificationTrace root)
    {
        StringBuilder builder = new StringBuilder("flowchart TD").AppendLine();
        List<string> passed = [];
        List<string> failed = [];
        int counter = 0;

        WriteTrace(root, builder, ref counter, passed, failed);

        builder.AppendLine("    classDef pass fill:#d4edda,stroke:#28a745,color:#155724");
        builder.AppendLine("    classDef fail fill:#f8d7da,stroke:#dc3545,color:#721c24");

        if (passed.Count > 0)
            builder.Append("    class ").Append(string.Join(",", passed)).AppendLine(" pass");

        if (failed.Count > 0)
            builder.Append("    class ").Append(string.Join(",", failed)).AppendLine(" fail");

        return builder.ToString().TrimEnd();
    }

    // A flat loop on the caller's thread, as WriteTrace: an entry is a node to declare with its parent's id, or (Node
    // null) the edge to its parent, written once the subtree beneath it is.
    private static void WriteNode(SpecificationNode root, StringBuilder builder)
    {
        Stack<(SpecificationNode? Node, string? Text)> pending = new();
        pending.Push((root, null));
        int counter = 0;

        while (pending.TryPop(out (SpecificationNode? Node, string? Text) entry))
        {
            if (entry.Node is null)
            {
                builder.Append("    ").AppendLine(entry.Text);
                continue;
            }

            SpecificationNode node = entry.Node;
            string id = "n" + counter++;
            Declare(builder, id, node, node.Label);

            if (entry.Text is not null)
                pending.Push((null, entry.Text + " --> " + id));

            for (int i = node.Children.Count - 1; i >= 0; i--)
                pending.Push((node.Children[i], id));
        }
    }

    // A flat loop on the caller's thread: ValuesText runs the ToString of the traced values, which may take a lock
    // the caller holds. An entry is a trace to declare with its parent's id, or (Trace null) the edge to its parent,
    // written once the subtree beneath it is.
    private static void WriteTrace(SpecificationTrace root, StringBuilder builder, ref int counter,
        List<string> passed, List<string> failed)
    {
        Stack<(SpecificationTrace? Trace, string? Text)> pending = new();
        pending.Push((root, null));

        while (pending.TryPop(out (SpecificationTrace? Trace, string? Text) entry))
        {
            if (entry.Trace is null)
            {
                builder.Append("    ").AppendLine(entry.Text);
                continue;
            }

            SpecificationTrace trace = entry.Trace;
            string id = "n" + counter++;
            string values = trace.ValuesText();
            Declare(builder, id, trace.Node, values.Length == 0 ? trace.Node.Label : trace.Node.Label + " | " + values);
            (trace.IsSatisfied ? passed : failed).Add(id);

            if (entry.Text is not null)
                pending.Push((null, entry.Text + " --> " + id));

            for (int i = trace.Children.Count - 1; i >= 0; i--)
                pending.Push((trace.Children[i], id));
        }
    }

    private static void Declare(StringBuilder builder, string id, SpecificationNode node, string label)
    {
        string escaped = Escape(label);
        builder.Append("    ").Append(id)
            .Append(node.IsLeaf ? "[\"" : "{{\"").Append(escaped).Append(node.IsLeaf ? "\"]" : "\"}}")
            .AppendLine();
    }

    // Mermaid reads entity codes inside quoted labels; raw quotes and angle brackets break the parser.
    private static string Escape(string label)
    {
        return label.Replace("&", "#amp;").Replace("\"", "#quot;").Replace("<", "#lt;").Replace(">", "#gt;");
    }
}
