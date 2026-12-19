using System.Text;

namespace Masterly.Specification;

/// <summary>
/// The result of analysing a specification as a propositional formula over its distinct conditions.
/// </summary>
/// <remarks>
/// Conditions are treated as independent propositions. A positive answer is therefore a proof
/// (a tautology really is always satisfied), while a negative answer only means the property could not
/// be established from the boolean structure alone: <c>Age &gt; 20 AND Age &lt; 10</c> is unsatisfiable,
/// but not for a reason this analysis can see.
/// </remarks>
public sealed class SpecificationAnalysis
{
    private readonly bool[] _outcomes;

    internal SpecificationAnalysis(LogicFormula formula, IReadOnlyList<string> conditions)
    {
        Conditions = conditions;

        int count = conditions.Count;
        int rows = 1 << count;
        bool[] outcomes = new bool[rows];
        bool[] assignment = new bool[count];
        int satisfying = 0;

        for (int row = 0; row < rows; row++)
        {
            LogicFormula.Assign(assignment, row);
            outcomes[row] = formula.Evaluate(assignment);

            if (outcomes[row])
                satisfying++;
        }

        // A condition is redundant when flipping it never changes the outcome. Rows that differ only
        // in condition i are one bit apart, so this needs no further evaluation of the formula.
        List<string> redundant = [];

        nextCondition:
        for (int i = 0; i < count; i++)
        {
            int bit = 1 << (count - 1 - i);

            for (int row = 0; row < rows; row++)
            {
                if (outcomes[row] != outcomes[row ^ bit])
                    continue nextCondition;
            }

            redundant.Add(conditions[i]);
        }

        _outcomes = outcomes;
        SatisfyingAssignments = satisfying;
        IsTautology = satisfying == rows;
        IsContradiction = satisfying == 0;
        RedundantConditions = redundant;
    }

    /// <summary>
    /// Gets the distinct conditions the specification is built from. Structurally identical conditions
    /// are counted once, and a comparison and its opposite (<c>Age &gt;= 18</c> and <c>Age &lt; 18</c>)
    /// count as one condition and its negation.
    /// </summary>
    public IReadOnlyList<string> Conditions { get; }

    /// <summary>
    /// Gets a value indicating whether the specification is satisfied by every object.
    /// </summary>
    public bool IsTautology { get; }

    /// <summary>
    /// Gets a value indicating whether the specification can never be satisfied.
    /// </summary>
    public bool IsContradiction { get; }

    /// <summary>
    /// Gets a value indicating whether the outcome depends on the object being tested.
    /// </summary>
    public bool IsContingent => !IsTautology && !IsContradiction;

    /// <summary>
    /// Gets the conditions that never change the outcome, whatever the other conditions evaluate to.
    /// These can be removed without changing what the specification matches.
    /// </summary>
    public IReadOnlyList<string> RedundantConditions { get; }

    /// <summary>
    /// Gets the number of rows of the truth table for which the specification is satisfied.
    /// </summary>
    public int SatisfyingAssignments { get; }

    /// <summary>
    /// Gets the full truth table, one row per combination of condition outcomes.
    /// </summary>
    public IReadOnlyList<TruthTableRow> TruthTable => field ??= BuildTruthTable();

    /// <summary>
    /// Renders the truth table as text, with a legend naming each condition.
    /// </summary>
    public string ToTruthTableString()
    {
        StringBuilder builder = new();

        for (int i = 0; i < Conditions.Count; i++)
            builder.Append('C').Append(i + 1).Append(" = ").AppendLine(Conditions[i]);

        builder.AppendLine();
        builder.AppendLine(string.Join(" | ", Conditions.Select(static (_, i) => ("C" + (i + 1)).PadRight(5)).Append("Result")));

        foreach (TruthTableRow row in TruthTable)
            builder.AppendLine(string.Join(" | ", row.Values.Select(static v => (v ? "true" : "false").PadRight(5)).Append(row.Result ? "true" : "false")));

        return builder.ToString().TrimEnd();
    }

    private List<TruthTableRow> BuildTruthTable()
    {
        List<TruthTableRow> table = new(_outcomes.Length);

        for (int row = 0; row < _outcomes.Length; row++)
        {
            bool[] assignment = new bool[Conditions.Count];
            LogicFormula.Assign(assignment, row);
            table.Add(new TruthTableRow(assignment, _outcomes[row]));
        }

        return table;
    }
}
