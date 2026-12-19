using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Masterly.Specification;

/// <summary>
/// Renders a predicate body as compact, C#-like text: <c>Age >= 18 &amp;&amp; Name.StartsWith("A")</c>.
/// The root parameter is dropped, so members read as plain names. A captured <see cref="IQueryable"/> is shown
/// by its element type and never enumerated, so describing a specification does not run a query.
/// </summary>
internal sealed class ExpressionFormatter
{
    private const int MaxSequenceItems = 10;

    private readonly ParameterExpression? _root;

    private ExpressionFormatter(ParameterExpression? root)
    {
        _root = root;
    }

    internal static string Format(LambdaExpression lambda)
    {
        return new ExpressionFormatter(lambda.Parameters.Count > 0 ? lambda.Parameters[0] : null).Write(lambda.Body);
    }

    internal static string Format(Expression body, ParameterExpression root)
    {
        return new ExpressionFormatter(root).Write(body);
    }

    internal static string FormatValue(object? value) => value switch
    {
        null => "null",
        string text => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"",
        char character => "'" + character + "'",
        bool boolean => boolean ? "true" : "false",
        DateTime dateTime => dateTime.TimeOfDay == TimeSpan.Zero
            ? dateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : dateTime.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture),
        DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
        DateOnly dateOnly => dateOnly.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TimeOnly timeOnly => timeOnly.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
        Enum enumValue => enumValue.GetType().Name + "." + enumValue,
        Delegate => "<delegate>",
        Type type => type.Name,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        IQueryable query => "IQueryable<" + query.ElementType.Name + ">",
        IEnumerable sequence => FormatSequence(sequence),
        // ToString() may return null; the text is only ever concatenated or joined, where null reads as empty.
        _ => value.ToString() ?? string.Empty
    };

    private static string FormatSequence(IEnumerable sequence)
    {
        List<string> items = [];
        bool truncated = false;

        foreach (object? item in sequence)
        {
            if (items.Count == MaxSequenceItems)
            {
                truncated = true;
                break;
            }

            items.Add(FormatValue(item));
        }

        return "[" + string.Join(", ", items) + (truncated ? ", ..." : string.Empty) + "]";
    }

    // A long chain is written on StackGuard's large-stack thread once the caller's stack runs low.
    private string Write(Expression expression) =>
        StackGuard.HasSufficientStack() ? WriteNode(expression) : StackGuard.RunOnEmptyStack(WriteNode, expression);

    private string WriteNode(Expression expression) => expression switch
    {
        BinaryExpression binary => WriteBinary(binary),
        UnaryExpression unary => WriteUnary(unary),
        MemberExpression member => WriteMember(member),
        ConstantExpression constant => FormatValue(constant.Value),
        ParameterExpression parameter => parameter.Name ?? "x",
        MethodCallExpression call => WriteCall(call),
        LambdaExpression lambda => WriteLambda(lambda),
        ConditionalExpression conditional =>
            "(" + Write(conditional.Test) + " ? " + Write(conditional.IfTrue) + " : " + Write(conditional.IfFalse) + ")",
        InvocationExpression invocation => WriteInvocation(invocation),
        TypeBinaryExpression typeBinary => WriteReceiver(typeBinary.Expression) + " is " + typeBinary.TypeOperand.Name,
        NewArrayExpression newArray => "[" + string.Join(", ", newArray.Expressions.Select(Write)) + "]",
        NewExpression newExpression =>
            "new " + newExpression.Type.Name + "(" + string.Join(", ", newExpression.Arguments.Select(Write)) + ")",
        _ => StackGuard.ToText(expression)
    };

    private string WriteBinary(BinaryExpression binary)
    {
        if (binary.NodeType == ExpressionType.ArrayIndex)
            return Write(binary.Left) + "[" + Write(binary.Right) + "]";

        if (IsLogical(binary.NodeType))
            return WriteLogicalChain(binary);

        if (IsComparison(binary.NodeType) && TryWriteEnumComparison(binary, out string? enumComparison))
            return enumComparison;

        if (binary.Left.NodeType == binary.NodeType && !IsComparison(binary.NodeType))
            return WriteLeftChain(binary);

        return WriteOperand(binary.Left) + " " + Symbol(binary.NodeType) + " " + WriteOperand(binary.Right);
    }

    // A left-nested chain such as ((a | b) | c) | d, as a loop builds it, is written in one pass: concatenating it
    // level by level copies the text written so far at every level, which is quadratic in the length of the chain.
    private string WriteLeftChain(BinaryExpression binary)
    {
        List<BinaryExpression> chain = [];
        Expression left = binary;
        while (left is BinaryExpression link && link.NodeType == binary.NodeType)
        {
            chain.Add(link);
            left = link.Left;
        }

        string symbol = " " + Symbol(binary.NodeType) + " ";
        StringBuilder text = new StringBuilder().Append('(', chain.Count - 1).Append(WriteOperand(left));
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            if (i < chain.Count - 1)
                text.Append(')');

            text.Append(symbol).Append(WriteOperand(chain[i].Right));
        }

        return text.ToString();
    }

    // a && b && c is written in one pass, however it nests: concatenating it level by level copies the text written so far
    // at every level, which is quadratic in the length of the chain. An operand that is a junction of the same kind is
    // written without parentheses, so its operands are written in its place.
    private string WriteLogicalChain(BinaryExpression binary)
    {
        string symbol = " " + Symbol(binary.NodeType) + " ";
        StringBuilder text = new();
        Stack<Expression> pending = new();
        pending.Push(binary);
        bool first = true;

        while (pending.TryPop(out Expression? operand))
        {
            if (operand is BinaryExpression junction && junction.NodeType == binary.NodeType)
            {
                pending.Push(junction.Right);
                pending.Push(junction.Left);
                continue;
            }

            if (!first)
                text.Append(symbol);

            text.Append(WriteLogicalOperand(operand, binary.NodeType));
            first = false;
        }

        return text.ToString();
    }

    private string WriteLogicalOperand(Expression operand, ExpressionType parent)
    {
        string text = Write(operand);
        Expression stripped = StripConversions(operand);
        bool mixed = stripped is BinaryExpression child && IsLogical(child.NodeType) && child.NodeType != parent;
        return mixed ? "(" + text + ")" : text;
    }

    private string WriteOperand(Expression operand)
    {
        string text = Write(operand);
        return IsCompound(StripConversions(operand)) ? "(" + text + ")" : text;
    }

    // The C# compiler lowers enum comparisons to integers: Convert(x.Status) == 1.
    private bool TryWriteEnumComparison(BinaryExpression binary, [NotNullWhen(true)] out string? text)
    {
        text = null;

        if (TryGetEnumOperand(binary.Left, out Expression? enumOperand, out Type? enumType)
            && StripConversions(binary.Right) is ConstantExpression { Value: object rightValue })
        {
            text = Write(enumOperand) + " " + Symbol(binary.NodeType) + " " + FormatEnum(enumType, rightValue);
            return true;
        }

        if (TryGetEnumOperand(binary.Right, out enumOperand, out enumType)
            && StripConversions(binary.Left) is ConstantExpression { Value: object leftValue })
        {
            text = FormatEnum(enumType, leftValue) + " " + Symbol(binary.NodeType) + " " + Write(enumOperand);
            return true;
        }

        return false;
    }

    private static bool TryGetEnumOperand(Expression expression,
        [NotNullWhen(true)] out Expression? operand, [NotNullWhen(true)] out Type? enumType)
    {
        operand = null;
        enumType = null;

        if (expression is not UnaryExpression { NodeType: ExpressionType.Convert } unary)
            return false;

        Type operandType = Nullable.GetUnderlyingType(unary.Operand.Type) ?? unary.Operand.Type;
        if (!operandType.IsEnum || unary.Operand is ConstantExpression)
            return false;

        operand = unary.Operand;
        enumType = operandType;
        return true;
    }

    // Only an integer names an enum member. Enum.ToObject rejects other values on recent runtimes but,
    // on .NET 8, turns a double into the member with the same bit pattern: 1.5 would read as the first member.
    private static string FormatEnum(Type enumType, object value)
    {
        bool integral = Type.GetTypeCode(value.GetType()) is TypeCode.SByte or TypeCode.Byte or TypeCode.Int16
            or TypeCode.UInt16 or TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Int64 or TypeCode.UInt64;

        return FormatValue(integral && value is not Enum ? Enum.ToObject(enumType, value) : value);
    }

    private string WriteUnary(UnaryExpression unary) => unary.NodeType switch
    {
        // C# compiles ~ to the same node as !; the operand type, or the operator method, tells them apart.
        ExpressionType.Not when IsBitwiseComplement(unary) => "~" + WriteOperand(unary.Operand),

        ExpressionType.Not => WriteNegation(unary),

        ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.Quote or ExpressionType.TypeAs =>
            Write(unary.Operand),

        ExpressionType.Negate or ExpressionType.NegateChecked => "-" + WriteOperand(unary.Operand),

        ExpressionType.ArrayLength => WriteReceiver(unary.Operand) + ".Length",

        _ => unary.NodeType + "(" + Write(unary.Operand) + ")"
    };

    private string WriteNegation(UnaryExpression unary)
    {
        string operand = Write(unary.Operand);
        Expression stripped = StripConversions(unary.Operand);
        bool simple = stripped is MemberExpression or MethodCallExpression or ParameterExpression
            or BinaryExpression { NodeType: ExpressionType.ArrayIndex };
        return simple ? "!" + operand : "!(" + operand + ")";
    }

    private string WriteMember(MemberExpression member)
    {
        if (member.Expression is null)
            return member.Member.DeclaringType?.Name + "." + member.Member.Name;

        // x.Age reads as Age; a capture that was not inlined reads as its variable name.
        if (member.Expression == _root || member.Expression is ConstantExpression)
            return member.Member.Name;

        if (member.Member.Name == "Value" && Nullable.GetUnderlyingType(member.Expression.Type) is not null)
            return Write(member.Expression);

        return WriteReceiver(member.Expression) + "." + member.Member.Name;
    }

    private string WriteCall(MethodCallExpression call)
    {
        if (IsConversionOperator(call))
            return Write(call.Arguments[0]);

        if (call.Object is not null)
        {
            if (call.Method is { IsSpecialName: true, Name: "get_Item" })
                return WriteReceiver(call.Object) + "[" + WriteArguments(call.Arguments, 0) + "]";

            return WriteReceiver(call.Object) + "." + call.Method.Name + "(" + WriteArguments(call.Arguments, 0) + ")";
        }

        if (call.Arguments.Count > 0 && call.Method.IsDefined(typeof(ExtensionAttribute), false))
            return WriteReceiver(call.Arguments[0]) + "." + call.Method.Name + "(" + WriteArguments(call.Arguments, 1) + ")";

        return call.Method.DeclaringType?.Name + "." + call.Method.Name + "(" + WriteArguments(call.Arguments, 0) + ")";
    }

    private string WriteArguments(IReadOnlyList<Expression> arguments, int start)
    {
        return string.Join(", ", arguments.Skip(start).Select(Write));
    }

    private string WriteReceiver(Expression receiver)
    {
        string text = Write(receiver);
        Expression stripped = StripConversions(receiver);
        return IsCompound(stripped) || stripped is LambdaExpression ? "(" + text + ")" : text;
    }

    private string WriteLambda(LambdaExpression lambda)
    {
        string? parameters = lambda.Parameters.Count == 1
            ? lambda.Parameters[0].Name
            : "(" + string.Join(", ", lambda.Parameters.Select(static p => p.Name)) + ")";

        return parameters + " => " + Write(lambda.Body);
    }

    private string WriteInvocation(InvocationExpression invocation)
    {
        string target = invocation.Expression is ConstantExpression ? "<predicate>" : WriteReceiver(invocation.Expression);
        return target + "(" + WriteArguments(invocation.Arguments, 0) + ")";
    }

    private static bool IsBitwiseComplement(UnaryExpression not)
    {
        return not.Method is null
            ? (Nullable.GetUnderlyingType(not.Operand.Type) ?? not.Operand.Type) != typeof(bool)
            : not.Method.Name == "op_OnesComplement";
    }

    // An array access reads as one unit, like a member; any other binary node needs parentheses as an operand.
    private static bool IsCompound(Expression expression)
    {
        return expression is BinaryExpression { NodeType: not ExpressionType.ArrayIndex };
    }

    private static Expression StripConversions(Expression expression)
    {
        return StripConversionNodes(expression);
    }

    /// <summary>
    /// Removes conversions that do not change what an expression means to a reader: casts, quotes and
    /// calls to implicit or explicit conversion operators.
    /// </summary>
    /// <remarks>
    /// From C# 14, <c>array.Contains(x)</c> in a lambda binds to the span overload, which wraps the
    /// array in <c>ReadOnlySpan&lt;T&gt;.op_Implicit</c>.
    /// </remarks>
    internal static Expression StripConversionNodes(Expression expression)
    {
        while (true)
        {
            if (expression is UnaryExpression
                {
                    NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.Quote
                } unary)
                expression = unary.Operand;
            else if (expression is MethodCallExpression call && IsConversionOperator(call))
                expression = call.Arguments[0];
            else
                return expression;
        }
    }

    private static bool IsConversionOperator(MethodCallExpression call)
    {
        return call is
        {
            Object: null,
            Arguments.Count: 1,
            Method: { IsSpecialName: true, Name: "op_Implicit" or "op_Explicit" }
        };
    }

    private static bool IsLogical(ExpressionType type)
    {
        return type is ExpressionType.AndAlso or ExpressionType.OrElse;
    }

    internal static bool IsComparison(ExpressionType type)
    {
        return type is ExpressionType.Equal or ExpressionType.NotEqual
            or ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual
            or ExpressionType.LessThan or ExpressionType.LessThanOrEqual;
    }

    private static string Symbol(ExpressionType type) => type switch
    {
        ExpressionType.AndAlso => "&&",
        ExpressionType.OrElse => "||",
        ExpressionType.Equal => "==",
        ExpressionType.NotEqual => "!=",
        ExpressionType.GreaterThan => ">",
        ExpressionType.GreaterThanOrEqual => ">=",
        ExpressionType.LessThan => "<",
        ExpressionType.LessThanOrEqual => "<=",
        ExpressionType.Add or ExpressionType.AddChecked => "+",
        ExpressionType.Subtract or ExpressionType.SubtractChecked => "-",
        ExpressionType.Multiply or ExpressionType.MultiplyChecked => "*",
        ExpressionType.Divide => "/",
        ExpressionType.Modulo => "%",
        ExpressionType.And => "&",
        ExpressionType.Or => "|",
        ExpressionType.ExclusiveOr => "^",
        ExpressionType.Coalesce => "??",
        _ => type.ToString()
    };
}
