namespace Masterly.Specification;

/// <summary>
/// Extension methods that reason about specifications as boolean formulas.
/// </summary>
public static class SpecificationLogicExtensions
{
    /// <summary>
    /// Analyses the boolean structure of the specification: whether it is always or never satisfied,
    /// which conditions are redundant, and its truth table.
    /// </summary>
    /// <exception cref="NotSupportedException">The specification has more than 16 distinct conditions.</exception>
    public static SpecificationAnalysis Analyze<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        LogicAtoms atoms = new();
        LogicFormula formula = LogicFormula.Build(SpecificationTreeBuilder.Build(specification), atoms);
        atoms.EnsureWithinLimit();
        return new SpecificationAnalysis(formula, atoms.Descriptions);
    }

    /// <summary>
    /// Determines whether two specifications have the same outcome for every combination of their
    /// conditions. True is a proof of equivalence; false means equivalence could not be shown.
    /// </summary>
    public static bool IsEquivalentTo<T>(this ISpecification<T> specification, ISpecification<T> other)
    {
        return Compare(specification, other, static (left, right) => left == right);
    }

    /// <summary>
    /// Determines whether every object that satisfies this specification necessarily satisfies
    /// <paramref name="other"/>. True is a proof; false means it could not be shown.
    /// </summary>
    public static bool Entails<T>(this ISpecification<T> specification, ISpecification<T> other)
    {
        return Compare(specification, other, static (left, right) => !left || right);
    }

    /// <summary>
    /// Determines whether no object can satisfy both specifications. True is a proof; false means it
    /// could not be shown.
    /// </summary>
    public static bool IsMutuallyExclusiveWith<T>(this ISpecification<T> specification, ISpecification<T> other)
    {
        return Compare(specification, other, static (left, right) => !(left && right));
    }

    private static bool Compare<T>(ISpecification<T> specification, ISpecification<T> other, Func<bool, bool, bool> holds)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(other);

        LogicAtoms atoms = new();
        LogicFormula left = LogicFormula.Build(SpecificationTreeBuilder.Build(specification), atoms);
        LogicFormula right = LogicFormula.Build(SpecificationTreeBuilder.Build(other), atoms);
        atoms.EnsureWithinLimit();

        long rows = 1L << atoms.Count;
        bool[] assignment = new bool[atoms.Count];

        for (long row = 0; row < rows; row++)
        {
            LogicFormula.Assign(assignment, row);
            if (!holds(left.Evaluate(assignment), right.Evaluate(assignment)))
                return false;
        }

        return true;
    }
}
