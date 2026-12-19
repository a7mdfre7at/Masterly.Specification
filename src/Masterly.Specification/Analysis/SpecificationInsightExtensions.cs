using System.Text;

namespace Masterly.Specification;

/// <summary>
/// Extension methods that expose the structure of a specification: as a tree, as text, as a diagram,
/// and as a per-node evaluation trace.
/// </summary>
public static class SpecificationInsightExtensions
{
    /// <summary>
    /// Returns the logical structure of the specification. Composites built with the library keep the
    /// names of their parts; any other specification is decomposed from its expression.
    /// </summary>
    public static SpecificationNode ToTree<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return SpecificationTreeBuilder.Build(specification);
    }

    /// <summary>
    /// Evaluates every node of the specification against <paramref name="obj"/> and reports which
    /// conditions passed, which failed, and the member values each one saw.
    /// </summary>
    public static SpecificationTrace Trace<T>(this ISpecification<T> specification, T obj)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return SpecificationTrace.Evaluate(SpecificationTreeBuilder.Build(specification), obj);
    }

    /// <summary>
    /// Describes the specification in one line of business-readable text, using names where they
    /// exist: <c>Adult AND (Premium OR Location == "Amman")</c>.
    /// </summary>
    public static string Describe<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        StringBuilder builder = new();
        DescribeNode(SpecificationTreeBuilder.Build(specification), true, builder);
        return builder.ToString();
    }

    /// <summary>
    /// Renders the structure of the specification as an indented tree.
    /// </summary>
    public static string ToTreeString<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        StringBuilder builder = new();
        RenderTree(SpecificationTreeBuilder.Build(specification), builder);

        // The text trimmed in the builder: on a deep tree it is large, and TrimEnd would copy it once more.
        int length = builder.Length;
        while (length > 0 && char.IsWhiteSpace(builder[length - 1]))
            length--;

        return builder.ToString(0, length);
    }

    /// <summary>
    /// Renders the structure of the specification as a Mermaid flowchart.
    /// </summary>
    public static string ToMermaid<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return MermaidWriter.Write(SpecificationTreeBuilder.Build(specification));
    }

    // A flat loop. A line's indentation is written from the path to it, as SpecificationTrace.Render does, rather than
    // kept as a string per line: on a deep tree those strings would be as long as the lines themselves.
    private static void RenderTree(SpecificationNode root, StringBuilder builder)
    {
        Stack<(SpecificationNode Node, int Depth, bool Last)> pending = new();
        List<bool> continued = [];
        pending.Push((root, 0, true));

        while (pending.TryPop(out (SpecificationNode Node, int Depth, bool Last) entry))
        {
            if (entry.Depth > 0)
            {
                continued.RemoveRange(entry.Depth - 1, continued.Count - entry.Depth + 1);
                foreach (bool more in continued)
                    builder.Append(more ? "|   " : "    ");

                builder.Append(entry.Last ? "`-- " : "|-- ");
                continued.Add(!entry.Last);
            }

            builder.AppendLine(entry.Node.Label);

            for (int i = entry.Node.Children.Count - 1; i >= 0; i--)
                pending.Push((entry.Node.Children[i], entry.Depth + 1, i == entry.Node.Children.Count - 1));
        }
    }

    // Written into one builder: returning a string per node would copy the text of every level into the one above.
    private static void DescribeNode(SpecificationNode node, bool isRoot, StringBuilder builder)
    {
        if (!StackGuard.HasSufficientStack())
        {
            StackGuard.RunOnEmptyStack(state =>
            {
                DescribeNode(state.node, state.isRoot, state.builder);
                return true;
            }, (node, isRoot, builder));
            return;
        }

        // Below the root, a name stands in for whatever it names.
        if (node.Name is not null && !isRoot)
        {
            builder.Append(node.Name);
            return;
        }

        IReadOnlyList<SpecificationNode> children = node.Children;

        switch (node.Kind)
        {
            case SpecificationNodeKind.Condition:
                builder.Append(node.Description);
                break;

            case SpecificationNodeKind.Group:
                DescribeNode(children[0], false, builder);
                break;

            case SpecificationNodeKind.Not:
                builder.Append("NOT ");
                Operand(children[0], builder);
                break;

            case SpecificationNodeKind.Exactly or SpecificationNodeKind.AtLeast or SpecificationNodeKind.AtMost:
                builder.Append(node.Description).Append(" OF (");
                for (int i = 0; i < children.Count; i++)
                {
                    if (i > 0)
                        builder.Append(", ");

                    DescribeNode(children[i], false, builder);
                }

                builder.Append(')');
                break;

            case SpecificationNodeKind.Conditional:
                builder.Append("IF ");
                Operand(children[0], builder);
                builder.Append(" THEN ");
                Operand(children[1], builder);
                builder.Append(" ELSE ");
                Operand(children[2], builder);
                break;

            default:
                for (int i = 0; i < children.Count; i++)
                {
                    if (i > 0)
                        builder.Append(' ').Append(node.Description).Append(' ');

                    Operand(children[i], builder);
                }

                break;
        }
    }

    private static void Operand(SpecificationNode node, StringBuilder builder)
    {
        bool atomic = node.Name is not null || node.IsLeaf
            || node.Kind is SpecificationNodeKind.Not or SpecificationNodeKind.Exactly
                or SpecificationNodeKind.AtLeast or SpecificationNodeKind.AtMost;

        if (!atomic)
            builder.Append('(');

        DescribeNode(node, false, builder);

        if (!atomic)
            builder.Append(')');
    }
}
