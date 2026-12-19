using System.Text;

namespace Masterly.Specification;

/// <summary>
/// Generates human-readable explanations of specifications.
/// </summary>
public static class SpecificationExplainer
{
    /// <summary>
    /// Generates a human-readable explanation of the specification.
    /// </summary>
    public static string Explain<T>(ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        Expression<Func<T, bool>> expression = specification.ToExpression();
        return ExplainExpression(expression.Body);
    }

    /// <summary>
    /// Evaluates the specification and returns detailed results.
    /// </summary>
    public static EvaluationResult Evaluate<T>(ISpecification<T> specification, T obj)
    {
        ArgumentNullException.ThrowIfNull(specification);

        Expression<Func<T, bool>> expression = SpanCallNormalizer.NormalizeNullSafe(specification.ToExpression());
        List<EvaluationDetail> details = [];
        bool result = EvaluateExpression(expression.Body, expression.Parameters[0], obj, details);
        return new EvaluationResult(result, details);
    }

    private static string ExplainExpression(Expression expression)
    {
        StringBuilder text = new();
        Explain(expression, text);
        return text.ToString();
    }

    // Written into one builder: returning a string per node would copy the text of every level of a deep tree, such as
    // one alternating && and ||, into the level above, which is quadratic in its depth.
    private static void Explain(Expression expression, StringBuilder text)
    {
        if (!StackGuard.HasSufficientStack())
        {
            StackGuard.RunOnEmptyStack(state =>
            {
                Explain(state.expression, state.text);
                return true;
            }, (expression, text));
            return;
        }

        switch (expression)
        {
            case BinaryExpression binary:
                ExplainBinary(binary, text);
                break;
            case UnaryExpression unary:
                ExplainUnary(unary, text);
                break;
            case MethodCallExpression methodCall:
                ExplainMethodCall(methodCall, text);
                break;
            case MemberExpression member:
                ExplainMember(member, text);
                break;
            case ConstantExpression constant:
                text.Append(constant.Value?.ToString() ?? "null");
                break;
            case LambdaExpression lambda:
                Explain(lambda.Body, text);
                break;
            case ConditionalExpression conditional:
                ExplainConditional(conditional, text);
                break;
            default:
                text.Append(StackGuard.ToText(expression));
                break;
        }
    }

    // A left-nested chain such as ((a | b) | c) | d, as a loop builds it, is written in one pass rather than one level
    // at a time.
    private static void ExplainBinary(BinaryExpression binary, StringBuilder text)
    {
        List<BinaryExpression> chain = [];
        Expression left = binary;
        while (left is BinaryExpression link && link.NodeType == binary.NodeType)
        {
            chain.Add(link);
            left = link.Left;
        }

        string op = binary.NodeType switch
        {
            ExpressionType.AndAlso => "AND",
            ExpressionType.OrElse => "OR",
            ExpressionType.Equal => "==",
            ExpressionType.NotEqual => "!=",
            ExpressionType.GreaterThan => ">",
            ExpressionType.GreaterThanOrEqual => ">=",
            ExpressionType.LessThan => "<",
            ExpressionType.LessThanOrEqual => "<=",
            ExpressionType.Add => "+",
            _ => binary.NodeType.ToString()
        };

        bool logical = binary.NodeType is ExpressionType.AndAlso or ExpressionType.OrElse;
        text.Append('(', logical ? chain.Count : 0);
        Explain(left, text);
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            if (logical)
            {
                text.Append(") ").Append(op).Append(" (");
                Explain(chain[i].Right, text);
                text.Append(')');
            }
            else
            {
                text.Append(' ').Append(op).Append(' ');
                Explain(chain[i].Right, text);
            }
        }
    }

    private static void ExplainUnary(UnaryExpression unary, StringBuilder text)
    {
        switch (unary.NodeType)
        {
            case ExpressionType.Not:
                text.Append("NOT (");
                Explain(unary.Operand, text);
                text.Append(')');
                break;
            case ExpressionType.Convert:
                Explain(unary.Operand, text);
                break;
            default:
                text.Append(unary.NodeType).Append('(');
                Explain(unary.Operand, text);
                text.Append(')');
                break;
        }
    }

    private static void ExplainMethodCall(MethodCallExpression methodCall, StringBuilder text)
    {
        if (methodCall.Object is not null)
        {
            Explain(methodCall.Object, text);
            text.Append('.');
        }

        text.Append(methodCall.Method.Name).Append('(');
        for (int i = 0; i < methodCall.Arguments.Count; i++)
        {
            if (i > 0)
                text.Append(", ");

            Explain(methodCall.Arguments[i], text);
        }

        text.Append(')');
    }

    private static void ExplainMember(MemberExpression member, StringBuilder text)
    {
        if (member.Expression is not null and not ParameterExpression)
        {
            Explain(member.Expression, text);
            text.Append('.');
        }

        text.Append(member.Member.Name);
    }

    private static void ExplainConditional(ConditionalExpression conditional, StringBuilder text)
    {
        text.Append("IF (");
        Explain(conditional.Test, text);
        text.Append(") THEN ");
        Explain(conditional.IfTrue, text);
        text.Append(" ELSE ");
        Explain(conditional.IfFalse, text);
    }

    // Walks the && / || / ! spine with an explicit stack, so every condition is evaluated on the calling
    // thread whatever the length of the chain.
    private static bool EvaluateExpression<T>(Expression expression, ParameterExpression param, T obj,
        List<EvaluationDetail> details)
    {
        // Junctions whose left side is being evaluated, and negations of what is being evaluated.
        Stack<Expression> pending = new();
        Expression? current = expression;
        bool result = false;

        while (current is not null)
        {
            for (Expression? operand = FirstOperand(current); operand is not null; operand = FirstOperand(current))
            {
                pending.Push(current);
                current = operand;
            }

            result = EvaluateCondition(current, param, obj, details);
            current = null;

            // Both junctions short-circuit like the compiled expression, so a guard such as
            // "x.Name != null && x.Name.Length > 3" protects its right-hand side here too. A
            // condition that was not reached is not listed. A junction whose right side is reached
            // has the value of that side, so it is not kept.
            while (current is null && pending.TryPop(out Expression? parent))
            {
                if (parent.NodeType == ExpressionType.Not)
                    result = !result;
                else if (result == (parent.NodeType == ExpressionType.AndAlso))
                    current = ((BinaryExpression)parent).Right;
            }
        }

        return result;
    }

    private static Expression? FirstOperand(Expression expression)
    {
        return expression switch
        {
            BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse, Method: null } binary => binary.Left,
            // Only boolean negation; a user-defined "!" operator is a condition of its own.
            UnaryExpression { NodeType: ExpressionType.Not, Method: null } unary when unary.Operand.Type == typeof(bool) => unary.Operand,
            _ => null
        };
    }

    private static bool EvaluateCondition<T>(Expression expression, ParameterExpression param, T obj,
        List<EvaluationDetail> details)
    {
        Expression<Func<T, bool>> lambda = Expression.Lambda<Func<T, bool>>(expression, param);
        // The compiler's own stack guard would continue a long condition on the thread pool and wait for it. A short
        // one is compiled in place, so that evaluating thousands of conditions does not start a thread per condition.
        Func<T, bool> compiled = XorSpecification<T>.IsSmall(expression) && StackGuard.HasSufficientStackForCompiler()
            ? lambda.Compile()
            : StackGuard.Compile(lambda);
        bool result = compiled(obj);
        string explanation = ExplainExpression(expression);
        details.Add(new EvaluationDetail(explanation, result));
        return result;
    }
}
