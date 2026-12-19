namespace Masterly.Specification;

/// <summary>
/// A node in the logical structure of a specification, as returned by
/// <see cref="SpecificationInsightExtensions.ToTree{T}"/>.
/// </summary>
public sealed class SpecificationNode
{
    private static readonly IReadOnlyList<SpecificationNode> NoChildren = [];

    private Delegate? _compiled;

    internal SpecificationNode(
        SpecificationNodeKind kind,
        IReadOnlyList<SpecificationNode>? children,
        string? description = null,
        LambdaExpression? condition = null,
        int? count = null,
        string? name = null,
        string? message = null,
        string? code = null)
    {
        Kind = kind;
        Children = children ?? NoChildren;
        Description = description ?? DescribeOperator(kind, count);
        Condition = condition;
        Count = count;
        Name = name;
        Message = message;
        Code = code;
    }

    /// <summary>
    /// Gets the role of this node.
    /// </summary>
    public SpecificationNodeKind Kind { get; }

    /// <summary>
    /// Gets the business name, when the specification was named or is a user-defined class.
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// Gets the failure message attached with <c>WithMessage</c>, if any.
    /// </summary>
    public string? Message { get; }

    /// <summary>
    /// Gets the code attached with <c>WithCode</c>, if any.
    /// </summary>
    public string? Code { get; }

    /// <summary>
    /// Gets the condition text for a leaf, or the operator for a composite.
    /// </summary>
    public string Description { get; }

    /// <summary>
    /// Gets the predicate of a <see cref="SpecificationNodeKind.Condition"/> node; null for composites.
    /// </summary>
    public LambdaExpression? Condition { get; }

    /// <summary>
    /// Gets the required number of satisfied children for cardinality nodes.
    /// </summary>
    public int? Count { get; }

    /// <summary>
    /// Gets the child nodes.
    /// </summary>
    public IReadOnlyList<SpecificationNode> Children { get; }

    /// <summary>
    /// Gets a value indicating whether this node is a single condition.
    /// </summary>
    public bool IsLeaf => Kind == SpecificationNodeKind.Condition;

    /// <summary>
    /// Gets the text shown for this node: the name followed by the description when both exist.
    /// </summary>
    public string Label
    {
        get
        {
            if (Name is null)
                return Description;

            return IsLeaf ? Name + ": " + Description : Name + " (" + Description + ")";
        }
    }

    /// <summary>
    /// Enumerates this node and all of its descendants, parents first.
    /// </summary>
    public IEnumerable<SpecificationNode> DescendantsAndSelf()
    {
        // An explicit stack, so that a tree thousands of levels deep does not nest one iterator per level.
        Stack<SpecificationNode> pending = new();
        pending.Push(this);

        while (pending.TryPop(out SpecificationNode? current))
        {
            yield return current;

            for (int i = current.Children.Count - 1; i >= 0; i--)
                pending.Push(current.Children[i]);
        }
    }

    /// <summary>
    /// Enumerates the conditions at the leaves of this subtree.
    /// </summary>
    public IEnumerable<SpecificationNode> Leaves()
    {
        return DescendantsAndSelf().Where(static n => n.IsLeaf);
    }

    public override string ToString()
    {
        return Label;
    }

    internal SpecificationNode WithMetadata(string? name, string? message, string? code)
    {
        return new SpecificationNode(Kind, Children, Description, Condition, Count,
            name ?? Name, message ?? Message, code ?? Code);
    }

    internal Func<T, bool> Compile<T>()
    {
        Delegate? compiled = _compiled;
        if (compiled is null)
        {
            // A node is evaluated a handful of times at most, so interpreting the condition is
            // far cheaper than emitting and JIT-compiling IL for it. The interpreter cannot hold
            // a span, so span-based collection calls are rewritten first, and a condition that still
            // uses a span (IndexOf, for example) is compiled instead.
            Expression<Func<T, bool>> condition = SpanCallNormalizer.NormalizeNullSafe((Expression<Func<T, bool>>)Condition!);
            compiled = SpanCallNormalizer.ProducesRefStruct(condition) ? StackGuard.Compile(condition) : StackGuard.Interpret(condition);
            _compiled = compiled;
        }

        return (Func<T, bool>)compiled;
    }

    /// <summary>
    /// Combines the outcomes of the children according to this node's operator.
    /// </summary>
    internal bool Combine(IReadOnlyList<bool> results) => Kind switch
    {
        SpecificationNodeKind.And => CountSatisfied(results) == results.Count,
        SpecificationNodeKind.Or => CountSatisfied(results) > 0,
        SpecificationNodeKind.Not => !results[0],
        SpecificationNodeKind.Group => results[0],
        SpecificationNodeKind.Xor => results[0] ^ results[1],
        SpecificationNodeKind.Implies => !results[0] || results[1],
        SpecificationNodeKind.Iff => results[0] == results[1],
        SpecificationNodeKind.Nand => !(results[0] && results[1]),
        SpecificationNodeKind.Nor => !(results[0] || results[1]),
        SpecificationNodeKind.AndNot => results[0] && !results[1],
        SpecificationNodeKind.Exactly => CountSatisfied(results) == Count,
        SpecificationNodeKind.AtLeast => CountSatisfied(results) >= Count,
        SpecificationNodeKind.AtMost => CountSatisfied(results) <= Count,
        SpecificationNodeKind.Conditional => results[0] ? results[1] : results[2],
        _ => throw new InvalidOperationException("A condition has no children to combine.")
    };

    // The logic analysis calls Combine once per node per truth-table row, so this stays a plain loop.
    private static int CountSatisfied(IReadOnlyList<bool> results)
    {
        int satisfied = 0;

        for (int i = 0; i < results.Count; i++)
        {
            if (results[i])
                satisfied++;
        }

        return satisfied;
    }

    private static string DescribeOperator(SpecificationNodeKind kind, int? count) => kind switch
    {
        SpecificationNodeKind.And => "AND",
        SpecificationNodeKind.Or => "OR",
        SpecificationNodeKind.Not => "NOT",
        SpecificationNodeKind.Xor => "XOR",
        SpecificationNodeKind.Implies => "IMPLIES",
        SpecificationNodeKind.Iff => "IFF",
        SpecificationNodeKind.Nand => "NAND",
        SpecificationNodeKind.Nor => "NOR",
        SpecificationNodeKind.AndNot => "AND NOT",
        SpecificationNodeKind.Exactly => "EXACTLY " + count,
        SpecificationNodeKind.AtLeast => "AT LEAST " + count,
        SpecificationNodeKind.AtMost => "AT MOST " + count,
        SpecificationNodeKind.Conditional => "IF / THEN / ELSE",
        SpecificationNodeKind.Group => "GROUP",
        _ => kind.ToString()
    };
}
