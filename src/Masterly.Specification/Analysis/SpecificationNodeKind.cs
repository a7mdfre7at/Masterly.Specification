namespace Masterly.Specification;

/// <summary>
/// The role a node plays in a specification tree.
/// </summary>
public enum SpecificationNodeKind
{
    /// <summary>A single condition that is not decomposed further.</summary>
    Condition,
    /// <summary>Every child must be satisfied.</summary>
    And,
    /// <summary>At least one child must be satisfied.</summary>
    Or,
    /// <summary>The single child must not be satisfied.</summary>
    Not,
    /// <summary>Exactly one of the two children must be satisfied.</summary>
    Xor,
    /// <summary>If the first child is satisfied, the second must be too.</summary>
    Implies,
    /// <summary>Both children must have the same outcome.</summary>
    Iff,
    /// <summary>The two children must not both be satisfied.</summary>
    Nand,
    /// <summary>Neither child may be satisfied.</summary>
    Nor,
    /// <summary>The first child must be satisfied and the second must not.</summary>
    AndNot,
    /// <summary>Exactly <see cref="SpecificationNode.Count"/> children must be satisfied.</summary>
    Exactly,
    /// <summary>At least <see cref="SpecificationNode.Count"/> children must be satisfied.</summary>
    AtLeast,
    /// <summary>At most <see cref="SpecificationNode.Count"/> children must be satisfied.</summary>
    AtMost,
    /// <summary>The first child selects which of the other two decides the outcome.</summary>
    Conditional,
    /// <summary>A named wrapper around a single child.</summary>
    Group
}
