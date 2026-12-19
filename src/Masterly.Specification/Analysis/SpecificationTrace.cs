using System.Collections;
using System.Text;

namespace Masterly.Specification;

/// <summary>
/// The outcome of evaluating one node of a specification against an object, with the outcomes of
/// every node beneath it. Produced by <see cref="SpecificationInsightExtensions.Trace{T}"/>.
/// </summary>
public sealed class SpecificationTrace
{
    private static readonly IReadOnlyList<SpecificationTrace> NoChildren = [];
    private static readonly IReadOnlyDictionary<string, object?> NoValues = new Dictionary<string, object?>();

    internal SpecificationTrace(
        SpecificationNode node,
        bool isSatisfied,
        IReadOnlyList<SpecificationTrace>? children,
        IReadOnlyDictionary<string, object?>? values,
        Exception? error)
    {
        Node = node;
        IsSatisfied = isSatisfied;
        Children = children ?? NoChildren;
        Values = values ?? NoValues;
        Error = error;
    }

    /// <summary>
    /// Gets the specification node that was evaluated.
    /// </summary>
    public SpecificationNode Node { get; }

    /// <summary>
    /// Gets a value indicating whether this node was satisfied. A node whose outcome depends on a
    /// condition that threw is not satisfied, whatever operator sits above that condition.
    /// </summary>
    public bool IsSatisfied { get; }

    /// <summary>
    /// Gets the outcomes of the child nodes. Every child is evaluated, including those a
    /// short-circuiting evaluation would have skipped, so the report is complete.
    /// </summary>
    public IReadOnlyList<SpecificationTrace> Children { get; }

    /// <summary>
    /// Gets the values of the members a condition read from the object, keyed by member path.
    /// Empty for composite nodes.
    /// </summary>
    public IReadOnlyDictionary<string, object?> Values { get; }

    /// <summary>
    /// Gets the exception thrown while evaluating this condition, if any. A condition that throws
    /// is reported as not satisfied. On a composite node, the error of a child that left its
    /// outcome undetermined; such a node is reported as not satisfied too.
    /// </summary>
    public Exception? Error { get; }

    /// <summary>
    /// Gets a value indicating whether any condition in this subtree threw.
    /// </summary>
    public bool HasErrors => DescendantsAndSelf().Any(static t => t.Error is not null);

    /// <summary>
    /// Enumerates this trace and all traces beneath it, parents first.
    /// </summary>
    public IEnumerable<SpecificationTrace> DescendantsAndSelf()
    {
        // An explicit stack, so that a tree thousands of levels deep does not nest one iterator per level.
        Stack<SpecificationTrace> pending = new();
        pending.Push(this);

        while (pending.TryPop(out SpecificationTrace? current))
        {
            yield return current;

            for (int i = current.Children.Count - 1; i >= 0; i--)
                pending.Push(current.Children[i]);
        }
    }

    /// <summary>
    /// Returns the nodes that decided the outcome: for a failed AND, the children that failed;
    /// for a satisfied OR, the children that passed; and so on down to individual conditions.
    /// A node that carries a failure message is reported as a whole.
    /// </summary>
    public IReadOnlyList<SpecificationTrace> GetCauses()
    {
        List<SpecificationTrace> causes = [];
        CollectCauses(this, causes);
        return causes;
    }

    /// <summary>
    /// Returns one sentence per cause when the specification is not satisfied; empty when it is.
    /// </summary>
    public IReadOnlyList<string> GetFailureReasons()
    {
        if (IsSatisfied)
            return [];

        return GetCauses().Select(DescribeCause).ToList();
    }

    /// <summary>
    /// Renders the trace as an indented tree with a PASS or FAIL marker on every node.
    /// </summary>
    public override string ToString()
    {
        StringBuilder builder = new();
        Render(builder);

        // The text trimmed in the builder: on a deep trace it is large, and TrimEnd would copy it once more.
        int length = builder.Length;
        while (length > 0 && char.IsWhiteSpace(builder[length - 1]))
            length--;

        return builder.ToString(0, length);
    }

    /// <summary>
    /// Renders the trace as a Mermaid flowchart in which satisfied nodes are green and failed nodes red.
    /// </summary>
    public string ToMermaid()
    {
        return MermaidWriter.Write(this);
    }

    internal string ValuesText()
    {
        if (Values.Count == 0)
            return string.Empty;

        return string.Join(", ", Values.Select(static v => v.Key + " = " + DescribeValue(v.Value)));
    }

    // The conditions run in a flat loop on the caller's thread, as IsSatisfiedBy runs them: a getter may take a
    // lock the caller holds or read thread-static state. Only combining their outcomes walks the tree, and that
    // walk may continue on StackGuard's thread.
    internal static SpecificationTrace Evaluate<T>(SpecificationNode node, T obj)
    {
        Queue<SpecificationTrace> leaves = new();
        Stack<SpecificationNode> pending = new();
        pending.Push(node);

        while (pending.TryPop(out SpecificationNode? current))
        {
            if (current.IsLeaf)
                leaves.Enqueue(EvaluateCondition(current, obj));

            for (int i = current.Children.Count - 1; i >= 0; i--)
                pending.Push(current.Children[i]);
        }

        return Combine(node, leaves);
    }

    // Takes the outcomes of the conditions in the order Evaluate visited them, left to right.
    private static SpecificationTrace Combine(SpecificationNode node, Queue<SpecificationTrace> leaves)
    {
        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(state => Combine(state.node, state.leaves), (node, leaves));

        if (node.IsLeaf)
            return leaves.Dequeue();

        List<SpecificationTrace> children =
            [with(capacity: node.Children.Count), .. node.Children.Select(child => Combine(child, leaves))];

        bool result = node.Combine(children.Select(static c => c.IsSatisfied).ToList());
        Exception? error = FindUndeterminingError(node, children, result);
        return new SpecificationTrace(node, result && error is null, children, null, error);
    }

    // A child with an error has no outcome; it was combined as unsatisfied. The node is undetermined
    // when some outcome of those children would change its own. Only AND, OR and the counts take more
    // than three children, and they depend only on how many hold, so for them it is enough to make
    // the unknown children hold one after another.
    private static Exception? FindUndeterminingError(SpecificationNode node, List<SpecificationTrace> children, bool result)
    {
        List<int> unknown = [.. Enumerable.Range(0, children.Count).Where(i => children[i].Error is not null)];
        bool[] results = [.. children.Select(static c => c.IsSatisfied)];
        bool exhaustive = children.Count <= 3;
        int assignments = exhaustive ? 1 << unknown.Count : unknown.Count + 1;

        for (int assignment = 1; assignment < assignments; assignment++)
        {
            for (int i = 0; i < unknown.Count; i++)
                results[unknown[i]] = exhaustive ? (assignment & (1 << i)) != 0 : i < assignment;

            if (node.Combine(results) != result)
                return children[unknown[0]].Error;
        }

        return null;
    }

    private static SpecificationTrace EvaluateCondition<T>(SpecificationNode node, T obj)
    {
        bool result = false;
        Exception? error = null;

        try
        {
            // A long condition trips the interpreter's own stack guard however shallow the caller is, and that guard
            // would continue on the thread pool; the condition itself still runs here. A short one is compiled in place,
            // so that tracing thousands of leaves does not start a thread per leaf.
            Func<T, bool> condition = XorSpecification<T>.IsSmall(node.Condition!.Body) && StackGuard.HasSufficientStackForCompiler()
                ? node.Compile<T>()
                : StackGuard.RunOnEmptyStack(static n => n.Compile<T>(), node);
            result = condition(obj);
        }
        catch (Exception exception)
        {
            error = exception;
        }

        return new SpecificationTrace(node, result, null, MemberValueReader.Read(node.Condition, obj), error);
    }

    private static void CollectCauses(SpecificationTrace trace, List<SpecificationTrace> causes)
    {
        if (!StackGuard.HasSufficientStack())
        {
            StackGuard.RunOnEmptyStack(state =>
            {
                CollectCauses(state.trace, state.causes);
                return true;
            }, (trace, causes));
            return;
        }

        if (trace.Node.IsLeaf || (trace.Node.Message is not null && !trace.IsSatisfied))
        {
            causes.Add(trace);
            return;
        }

        IReadOnlyList<SpecificationTrace> children = trace.Children;

        if (trace.Error is not null)
        {
            foreach (SpecificationTrace child in children.Where(static c => c.Error is not null))
                CollectCauses(child, causes);

            return;
        }

        IEnumerable<SpecificationTrace> relevant = trace.Node.Kind switch
        {
            SpecificationNodeKind.And =>
                trace.IsSatisfied ? children : children.Where(static c => !c.IsSatisfied),

            SpecificationNodeKind.Or =>
                trace.IsSatisfied ? children.Where(static c => c.IsSatisfied) : children,

            SpecificationNodeKind.Nor =>
                trace.IsSatisfied ? children : children.Where(static c => c.IsSatisfied),

            SpecificationNodeKind.Nand =>
                trace.IsSatisfied ? children.Where(static c => !c.IsSatisfied) : children,

            SpecificationNodeKind.Implies =>
                !trace.IsSatisfied || children[0].IsSatisfied && children[1].IsSatisfied
                    ? children
                    : children.Where(static (c, i) => i == 0 ? !c.IsSatisfied : c.IsSatisfied),

            SpecificationNodeKind.AndNot =>
                trace.IsSatisfied
                    ? children
                    : children.Where(static (c, i) => i == 0 ? !c.IsSatisfied : c.IsSatisfied),

            SpecificationNodeKind.Conditional =>
                [children[0], children[0].IsSatisfied ? children[1] : children[2]],

            _ => children
        };

        foreach (SpecificationTrace child in relevant)
            CollectCauses(child, causes);
    }

    private static string DescribeCause(SpecificationTrace cause)
    {
        if (cause.Error is not null)
            return cause.Node.Label + " could not be evaluated: " + cause.Error.Message;

        string values = cause.ValuesText();
        string suffix = values.Length == 0 ? string.Empty : " (" + values + ")";

        if (!cause.IsSatisfied)
            return (cause.Node.Message ?? cause.Node.Label + " was not satisfied") + suffix;

        return cause.Node.Label + " was satisfied but must not be" + suffix;
    }

    // A flat loop on the caller's thread: formatting a value runs its ToString, which may take a lock the caller holds.
    // A line's indentation is written from the path to it, one segment per ancestor below the root ("|   " when that
    // ancestor has a later sibling, otherwise four spaces), rather than kept as a string per line: on a deep trace those
    // strings would be as long as the lines themselves.
    private void Render(StringBuilder builder)
    {
        Stack<(SpecificationTrace Trace, int Depth, bool Last)> pending = new();
        List<bool> continued = [];
        pending.Push((this, 0, true));

        while (pending.TryPop(out (SpecificationTrace Trace, int Depth, bool Last) entry))
        {
            SpecificationTrace trace = entry.Trace;
            if (entry.Depth > 0)
            {
                continued.RemoveRange(entry.Depth - 1, continued.Count - entry.Depth + 1);
                foreach (bool more in continued)
                    builder.Append(more ? "|   " : "    ");

                builder.Append(entry.Last ? "`-- " : "|-- ");
                continued.Add(!entry.Last);
            }

            builder.Append(trace.IsSatisfied ? "[PASS] " : "[FAIL] ").Append(trace.Node.Label);

            string values = trace.ValuesText();
            if (values.Length > 0)
                builder.Append("  (").Append(values).Append(')');

            if (trace.Error is not null)
                builder.Append("  !! ").Append(trace.Error.GetType().Name).Append(": ").Append(trace.Error.Message);

            builder.AppendLine();

            for (int i = trace.Children.Count - 1; i >= 0; i--)
                pending.Push((trace.Children[i], entry.Depth + 1, i == trace.Children.Count - 1));
        }
    }

    private static string DescribeValue(object? value)
    {
        if (value is IEnumerable sequence and not string)
        {
            List<object?> items = sequence.Cast<object?>().ToList();
            return items.All(IsSimple) ? ExpressionFormatter.FormatValue(items) : items.Count + " item(s)";
        }

        return ExpressionFormatter.FormatValue(value);
    }

    private static bool IsSimple(object? value)
    {
        if (value is null)
            return true;

        Type type = value.GetType();
        return type.IsPrimitive || type.IsEnum
            || value is string or decimal or DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan or Guid;
    }
}
