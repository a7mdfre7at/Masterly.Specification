namespace Masterly.Specification;

/// <summary>
/// A specification tree reduced to a propositional formula over numbered conditions.
/// </summary>
internal sealed class LogicFormula
{
    private readonly SpecificationNode _node;
    private readonly LogicFormula[]? _children;
    private readonly int _atom;
    private readonly bool _negated;
    private readonly bool? _constant;

    private LogicFormula(SpecificationNode node, LogicFormula[]? children, int atom, bool negated, bool? constant)
    {
        _node = node;
        _children = children;
        _atom = atom;
        _negated = negated;
        _constant = constant;
    }

    internal static LogicFormula Build(SpecificationNode node, LogicAtoms atoms)
    {
        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(state => Build(state.node, state.atoms), (node, atoms));

        if (!node.IsLeaf)
            return new LogicFormula(node, node.Children.Select(c => Build(c, atoms)).ToArray(), -1, false, null);

        // A leaf is only ever created from a predicate, so its condition is always present.
        LambdaExpression condition = node.Condition!;
        Expression body = ComparisonInverter.PutConstantOnRight(condition.Body);

        if (ExpressionSimplifier.TryGetConstant(body, out bool constant))
            return new LogicFormula(node, null, -1, false, constant);

        // Canonical forms are ==, >= and <=; the other three comparisons become their negations.
        bool negated = false;
        if (body is BinaryExpression
            {
                NodeType: ExpressionType.NotEqual or ExpressionType.LessThan or ExpressionType.GreaterThan
            } comparison
            && ComparisonInverter.TryInvert(comparison, out Expression? inverted))
        {
            body = inverted;
            negated = true;
        }

        int atom = atoms.IndexOf(Expression.Lambda(body, condition.Parameters));
        return new LogicFormula(node, null, atom, negated, null);
    }

    internal bool Evaluate(bool[] assignment)
    {
        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(Evaluate, assignment);

        if (_constant.HasValue)
            return _constant.Value;

        if (_children is null)
            return assignment[_atom] != _negated;

        bool[] results = new bool[_children.Length];
        for (int i = 0; i < _children.Length; i++)
            results[i] = _children[i].Evaluate(assignment);

        return _node.Combine(results);
    }

    internal static void Assign(bool[] assignment, long row)
    {
        // The first condition is the most significant bit and starts at true, as truth tables usually read.
        for (int i = 0; i < assignment.Length; i++)
            assignment[i] = (row & (1L << (assignment.Length - 1 - i))) == 0;
    }
}
