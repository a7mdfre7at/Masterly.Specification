namespace Masterly.Specification;

/// <summary>
/// Boolean simplification of predicate bodies: constant folding, double negation, comparison inversion,
/// idempotence, complement and absorption laws. Conditions are assumed to be side-effect free.
/// </summary>
internal static class ExpressionSimplifier
{
    private const int HashedNodes = 32;

    internal static Expression<Func<T, bool>> Simplify<T>(Expression<Func<T, bool>> expression)
    {
        Expression<Func<T, bool>> inlined = CapturedValueInliner.Inline(expression);
        return Expression.Lambda<Func<T, bool>>(SimplifyBoolean(inlined.Body), inlined.Parameters);
    }

    internal static Expression SimplifyBoolean(Expression expression)
    {
        if (expression.Type != typeof(bool))
            return expression;

        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(SimplifyBoolean, expression);

        return expression.NodeType switch
        {
            ExpressionType.AndAlso or ExpressionType.OrElse => SimplifyJunction((BinaryExpression)expression),

            // Only the built-in negation of a bool; a user-defined operator ! is left as written.
            ExpressionType.Not when IsLogicalNot(expression) => Negate(SimplifyBoolean(((UnaryExpression)expression).Operand)),

            ExpressionType.Conditional => SimplifyConditional((ConditionalExpression)expression),

            ExpressionType.Equal or ExpressionType.NotEqual => SimplifyBooleanEquality((BinaryExpression)expression),

            _ => expression
        };
    }

    private static bool IsLogicalNot(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Not, Method: null } not && not.Operand.Type == typeof(bool);

    /// <summary>
    /// Returns the logical negation of an already simplified boolean expression.
    /// </summary>
    internal static Expression Negate(Expression simplified)
    {
        if (TryGetConstant(simplified, out bool value))
            return Expression.Constant(!value);

        if (IsLogicalNot(simplified))
            return ((UnaryExpression)simplified).Operand;

        if (simplified is BinaryExpression binary && ComparisonInverter.TryInvert(binary, out Expression? inverted))
            return inverted;

        return Expression.Not(simplified);
    }

    internal static bool TryGetConstant(Expression expression, out bool value)
    {
        if (expression is ConstantExpression { Value: bool boolean })
        {
            value = boolean;
            return true;
        }

        value = false;
        return false;
    }

    // Iterative, so a chain of any length is flattened without recursing once per operand.
    internal static void Flatten(Expression expression, ExpressionType junction, List<Expression> terms)
    {
        Stack<Expression> pending = new();
        pending.Push(expression);

        while (pending.TryPop(out Expression? current))
        {
            if (current.NodeType == junction && current is BinaryExpression { Method: null } binary)
            {
                pending.Push(binary.Right);
                pending.Push(binary.Left);
            }
            else
            {
                terms.Add(current);
            }
        }
    }

    private static Expression SimplifyJunction(BinaryExpression junction)
    {
        if (junction.Method is not null)
            return junction;

        bool isAnd = junction.NodeType == ExpressionType.AndAlso;

        List<Expression> raw = [];
        Flatten(junction, junction.NodeType, raw);

        // Simplifying a term can surface another junction of the same kind, so flatten again.
        List<Expression> candidates = [];
        foreach (Expression term in raw)
            Flatten(SimplifyBoolean(term), junction.NodeType, candidates);

        List<Expression> terms = [];
        // The structural hashes of the terms kept so far, over their first nodes only so that hashing a term costs the
        // same however deep it is: a term whose hash (or whose complement's hash) is not among them cannot match one,
        // which keeps a long chain of distinct terms from being compared pairwise.
        HashSet<int> hashes = [];
        foreach (Expression candidate in candidates)
        {
            if (TryGetConstant(candidate, out bool constant))
            {
                if (constant == isAnd)
                    continue;                              // x && true, x || false

                return Expression.Constant(!isAnd);        // x && false, x || true
            }

            int hash = ExpressionEqualityComparer.GetHashCode(candidate, HashedNodes);
            if (hashes.Contains(hash) && Contains(terms, candidate))
                continue;                                  // x && x

            if (hashes.Contains(ExpressionEqualityComparer.GetHashCode(Negate(candidate), HashedNodes)) && ContainsComplementOf(terms, candidate))
                return Expression.Constant(!isAnd);        // x && !x, x || !x

            terms.Add(candidate);
            hashes.Add(hash);
        }

        Absorb(terms, isAnd);

        if (terms.Count == 0)
            return Expression.Constant(isAnd);

        Expression result = terms[0];
        for (int i = 1; i < terms.Count; i++)
            result = isAnd ? Expression.AndAlso(result, terms[i]) : Expression.OrElse(result, terms[i]);

        return result;
    }

    // x && (x || y) is x; x || (x && y) is x. Only an absorber that comes first may remove a
    // term: a later one may be guarded by the term it would remove (x.S != null || ... before x.S.Length).
    private static void Absorb(List<Expression> terms, bool isAnd)
    {
        ExpressionType inner = isAnd ? ExpressionType.OrElse : ExpressionType.AndAlso;

        for (int i = terms.Count - 1; i >= 0; i--)
        {
            if (terms[i].NodeType != inner)
                continue;

            List<Expression> innerTerms = [];
            Flatten(terms[i], inner, innerTerms);

            for (int j = 0; j < i; j++)
            {
                if (Contains(innerTerms, terms[j]))
                {
                    terms.RemoveAt(i);
                    break;
                }
            }
        }
    }

    private static Expression SimplifyConditional(ConditionalExpression conditional)
    {
        Expression test = SimplifyBoolean(conditional.Test);
        Expression ifTrue = SimplifyBoolean(conditional.IfTrue);
        Expression ifFalse = SimplifyBoolean(conditional.IfFalse);

        if (TryGetConstant(test, out bool testValue))
            return testValue ? ifTrue : ifFalse;

        if (StructurallyEqual(ifTrue, ifFalse))
            return ifTrue;

        if (TryGetConstant(ifTrue, out bool trueValue))
        {
            return trueValue
                ? SimplifyBoolean(Expression.OrElse(test, ifFalse))
                : SimplifyBoolean(Expression.AndAlso(Negate(test), ifFalse));
        }

        if (TryGetConstant(ifFalse, out bool falseValue))
        {
            return falseValue
                ? SimplifyBoolean(Expression.OrElse(Negate(test), ifTrue))
                : SimplifyBoolean(Expression.AndAlso(test, ifTrue));
        }

        return Expression.Condition(test, ifTrue, ifFalse);
    }

    // flag == true is flag; flag == false is !flag.
    private static Expression SimplifyBooleanEquality(BinaryExpression equality)
    {
        if (equality.Method is not null || equality.Left.Type != typeof(bool) || equality.Right.Type != typeof(bool))
            return equality;

        Expression left = SimplifyBoolean(equality.Left);
        Expression right = SimplifyBoolean(equality.Right);
        bool isEqual = equality.NodeType == ExpressionType.Equal;

        if (TryGetConstant(right, out bool rightValue))
            return rightValue == isEqual ? left : Negate(left);

        if (TryGetConstant(left, out bool leftValue))
            return leftValue == isEqual ? right : Negate(right);

        return isEqual ? Expression.Equal(left, right) : Expression.NotEqual(left, right);
    }

    private static bool Contains(List<Expression> terms, Expression candidate)
    {
        foreach (Expression term in terms)
        {
            if (StructurallyEqual(term, candidate))
                return true;
        }

        return false;
    }

    private static bool ContainsComplementOf(List<Expression> terms, Expression candidate)
    {
        Expression negated = Negate(candidate);

        foreach (Expression term in terms)
        {
            if (StructurallyEqual(term, negated))
                return true;
        }

        return false;
    }

    private static bool StructurallyEqual(Expression left, Expression right)
    {
        return ExpressionEqualityComparer.AreEqual(left, right, true);
    }
}
