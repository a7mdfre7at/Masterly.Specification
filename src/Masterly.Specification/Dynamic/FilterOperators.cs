using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using OperatorAlias = (string Canonical, bool Negated);

namespace Masterly.Specification;

/// <summary>
/// Operator names and their aliases.
/// </summary>
internal static class FilterOperators
{
    internal const string And = "and";
    internal const string Or = "or";

    internal const string Eq = "eq";
    internal const string Ne = "ne";
    internal const string Gt = "gt";
    internal const string Ge = "ge";
    internal const string Lt = "lt";
    internal const string Le = "le";
    internal const string Contains = "contains";
    internal const string StartsWith = "startswith";
    internal const string EndsWith = "endswith";
    internal const string In = "in";
    internal const string Between = "between";
    internal const string IsNull = "isnull";

    private static readonly FrozenDictionary<string, OperatorAlias> Aliases = CreateAliases(
        (Eq, false, ["eq", "==", "=", "equals", "equal"]),
        (Ne, false, ["ne", "!=", "<>", "neq", "notequals", "notequal"]),
        (Gt, false, ["gt", ">", "greaterthan"]),
        (Ge, false, ["ge", ">=", "gte", "greaterthanorequal"]),
        (Lt, false, ["lt", "<", "lessthan"]),
        (Le, false, ["le", "<=", "lte", "lessthanorequal"]),
        (Contains, false, ["contains"]),
        (Contains, true, ["notcontains", "doesnotcontain"]),
        (StartsWith, false, ["startswith", "beginswith"]),
        (StartsWith, true, ["notstartswith"]),
        (EndsWith, false, ["endswith"]),
        (EndsWith, true, ["notendswith"]),
        (In, false, ["in"]),
        (In, true, ["notin", "nin"]),
        (Between, false, ["between"]),
        (Between, true, ["notbetween"]),
        (IsNull, false, ["isnull", "null"]),
        (IsNull, true, ["isnotnull", "notnull"]));

    /// <summary>
    /// Resolves an operator or alias to its canonical name and whether the alias implies negation.
    /// </summary>
    internal static bool TryNormalize(string? @operator, [NotNullWhen(true)] out string? canonical, out bool negated)
    {
        if (string.IsNullOrWhiteSpace(@operator))
        {
            canonical = Eq;
            negated = false;
            return true;
        }

        if (Aliases.TryGetValue(@operator.Trim(), out OperatorAlias entry))
        {
            (canonical, negated) = entry;
            return true;
        }

        canonical = null;
        negated = false;
        return false;
    }

    internal static bool IsOr(string? logic)
    {
        if (string.IsNullOrWhiteSpace(logic))
            return false;

        ReadOnlySpan<char> name = logic.AsSpan().Trim();

        if (name is "&&" || name.Equals(And, StringComparison.OrdinalIgnoreCase))
            return false;

        if (name is "||" || name.Equals(Or, StringComparison.OrdinalIgnoreCase))
            return true;

        throw new SpecificationParseException($"Unknown logic '{logic}'. Use 'and' or 'or'.");
    }

    // Names are matched without regard to case, so "GT", "Gt" and "gt" are the same operator.
    private static FrozenDictionary<string, OperatorAlias> CreateAliases(
        params ReadOnlySpan<(string Canonical, bool Negated, string[] Names)> operators)
    {
        Dictionary<string, OperatorAlias> aliases = new(StringComparer.OrdinalIgnoreCase);

        foreach ((string canonical, bool negated, string[] names) in operators)
        {
            foreach (string name in names)
                aliases[name] = (canonical, negated);
        }

        return aliases.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
