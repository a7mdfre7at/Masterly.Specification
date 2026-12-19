namespace Masterly.Specification;

/// <summary>
/// Implemented by the specifications that combine others, so that each one describes itself: what it is in a
/// specification tree and what it combines. The analysis features read it instead of knowing every operator.
/// </summary>
/// <remarks>
/// A user-defined subclass inherits it, also when it overrides <see cref="ISpecification{T}.ToExpression"/> and so no
/// longer means what this says. Check <see cref="LibrarySpecification.ProvidesExpressionOf{T}"/> before relying on it.
/// </remarks>
internal interface ISpecificationOperator<T> : ISpecification<T>
{
    /// <summary>The role of the operator in a specification tree.</summary>
    SpecificationNodeKind Kind { get; }

    /// <summary>The specifications being combined, in order.</summary>
    IReadOnlyList<ISpecification<T>> Operands { get; }

    /// <summary>The number the operator compares the satisfied operands with, when it counts them.</summary>
    int? Count => null;

    /// <summary>
    /// Whether nested operators of this kind mean the same as one over all their operands, as <c>(a And b) And c</c> does.
    /// </summary>
    bool IsAssociative => false;
}
