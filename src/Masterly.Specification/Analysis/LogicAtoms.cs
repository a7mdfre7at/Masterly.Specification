namespace Masterly.Specification;

/// <summary>
/// The distinct conditions of one or more specifications, deduplicated structurally.
/// </summary>
internal sealed class LogicAtoms
{
    private const int MaxConditions = 16;

    private readonly List<LambdaExpression> _atoms = [];
    private readonly List<string> _descriptions = [];

    internal int Count => _atoms.Count;

    internal IReadOnlyList<string> Descriptions => _descriptions;

    internal int IndexOf(LambdaExpression atom)
    {
        for (int i = 0; i < _atoms.Count; i++)
        {
            if (ExpressionEqualityComparer.AreEqual(_atoms[i], atom, true))
                return i;
        }

        _atoms.Add(atom);
        _descriptions.Add(ExpressionFormatter.Format(atom));
        return _atoms.Count - 1;
    }

    internal void EnsureWithinLimit()
    {
        if (_atoms.Count > MaxConditions)
            throw new NotSupportedException(
                $"The specification has {_atoms.Count} distinct conditions; logical analysis supports at most {MaxConditions}.");
    }
}
