using System.Collections;
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Compares expression trees structurally. Lambda parameters are matched by position, so
/// <c>x => x.Age > 18</c> and <c>y => y.Age > 18</c> are equal.
/// </summary>
internal static class ExpressionEqualityComparer
{
    /// <summary>
    /// Determines whether two expression trees have the same shape.
    /// </summary>
    /// <param name="left">The first expression.</param>
    /// <param name="right">The second expression.</param>
    /// <param name="compareConstantsByValue">
    /// When false, reference-type constants (other than strings) must be the same instance, which is the
    /// condition under which one compiled delegate can stand in for the other. When true, arrays, lists and
    /// immutable arrays of values or strings (and strings) are compared element by element, any other
    /// reference-type collection only by instance (it may carry a comparer), and dates, offsets,
    /// floating-point numbers and decimals by their full representation (kind, offset, bits, scale).
    /// </param>
    internal static bool AreEqual(Expression? left, Expression? right, bool compareConstantsByValue)
    {
        return new Comparison(compareConstantsByValue).Equal(left, right);
    }

    /// <summary>
    /// Computes a hash that is equal for any two expressions that <see cref="AreEqual"/> reports as equal.
    /// With <paramref name="maxNodes"/>, only the first nodes of the tree (in visiting order) contribute.
    /// </summary>
    internal static int GetHashCode(Expression expression, int maxNodes = int.MaxValue)
    {
        HashingVisitor visitor = new(maxNodes);
        visitor.Visit(expression);
        return visitor.ToHashCode();
    }

    internal static bool SameMember(MemberInfo left, MemberInfo right)
    {
        if (ReferenceEquals(left, right) || left.Equals(right))
            return true;

        // The same member reached through different reflected types yields different MemberInfo instances.
        return left.MetadataToken == right.MetadataToken
            && left.Module.Equals(right.Module)
            && left.DeclaringType == right.DeclaringType;
    }

    /// <summary>
    /// Whether a constant is a string, or an array, list or non-default immutable array of values or
    /// strings: a sequence whose lookups use the elements' default equality, so its contents are its behaviour.
    /// </summary>
    private static bool IsPlainSequence(object value)
    {
        Type type = value.GetType();
        if (type == typeof(string))
            return true;

        Type? element = type.IsSZArray ? type.GetElementType()
            : type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(List<>)
                || (type.GetGenericTypeDefinition() == typeof(ImmutableArray<>) && !value.Equals(Activator.CreateInstance(type))))
                ? type.GetGenericArguments()[0]
            : null;

        return element is not null && (element.IsValueType || element == typeof(string));
    }

    private sealed class Comparison(bool byValue)
    {
        private readonly Dictionary<ParameterExpression, ParameterExpression> _parameters = new();

        internal bool Equal(Expression? left, Expression? right)
        {
            if (!StackGuard.HasSufficientStack())
                return StackGuard.RunOnEmptyStack(pair => Equal(pair.left, pair.right), (left, right));

            if (left is null || right is null)
                return left is null && right is null;

            if (left.NodeType != right.NodeType || left.Type != right.Type)
                return false;

            switch (left)
            {
                case LambdaExpression leftLambda:
                    return LambdaEqual(leftLambda, (LambdaExpression)right);

                case ParameterExpression leftParameter:
                    return _parameters.TryGetValue(leftParameter, out ParameterExpression? mapped)
                        ? mapped == right
                        : leftParameter == right;

                case ConstantExpression leftConstant:
                    return ConstantsEqual(leftConstant.Value, ((ConstantExpression)right).Value);

                case MemberExpression leftMember:
                    MemberExpression rightMember = (MemberExpression)right;
                    return SameMember(leftMember.Member, rightMember.Member)
                        && Equal(leftMember.Expression, rightMember.Expression);

                case MethodCallExpression leftCall:
                    MethodCallExpression rightCall = (MethodCallExpression)right;
                    return Equals(leftCall.Method, rightCall.Method)
                        && Equal(leftCall.Object, rightCall.Object)
                        && AllEqual(leftCall.Arguments, rightCall.Arguments);

                case BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } leftJunction:
                    return JunctionsEqual(leftJunction, (BinaryExpression)right);

                case BinaryExpression leftBinary:
                    BinaryExpression rightBinary = (BinaryExpression)right;
                    return Equals(leftBinary.Method, rightBinary.Method)
                        && leftBinary.IsLiftedToNull == rightBinary.IsLiftedToNull
                        && Equal(leftBinary.Left, rightBinary.Left)
                        && Equal(leftBinary.Right, rightBinary.Right)
                        && Equal(leftBinary.Conversion, rightBinary.Conversion);

                case UnaryExpression leftUnary:
                    UnaryExpression rightUnary = (UnaryExpression)right;
                    return Equals(leftUnary.Method, rightUnary.Method)
                        && Equal(leftUnary.Operand, rightUnary.Operand);

                case ConditionalExpression leftConditional:
                    ConditionalExpression rightConditional = (ConditionalExpression)right;
                    return Equal(leftConditional.Test, rightConditional.Test)
                        && Equal(leftConditional.IfTrue, rightConditional.IfTrue)
                        && Equal(leftConditional.IfFalse, rightConditional.IfFalse);

                case InvocationExpression leftInvocation:
                    InvocationExpression rightInvocation = (InvocationExpression)right;
                    return Equal(leftInvocation.Expression, rightInvocation.Expression)
                        && AllEqual(leftInvocation.Arguments, rightInvocation.Arguments);

                case TypeBinaryExpression leftTypeBinary:
                    TypeBinaryExpression rightTypeBinary = (TypeBinaryExpression)right;
                    return leftTypeBinary.TypeOperand == rightTypeBinary.TypeOperand
                        && Equal(leftTypeBinary.Expression, rightTypeBinary.Expression);

                case NewExpression leftNew:
                    NewExpression rightNew = (NewExpression)right;
                    return Equals(leftNew.Constructor, rightNew.Constructor)
                        && AllEqual(leftNew.Arguments, rightNew.Arguments);

                case NewArrayExpression leftArray:
                    return AllEqual(leftArray.Expressions, ((NewArrayExpression)right).Expressions);

                case IndexExpression leftIndex:
                    IndexExpression rightIndex = (IndexExpression)right;
                    return Equals(leftIndex.Indexer, rightIndex.Indexer)
                        && Equal(leftIndex.Object, rightIndex.Object)
                        && AllEqual(leftIndex.Arguments, rightIndex.Arguments);

                case DefaultExpression:
                    return true;

                default:
                    // Node kinds that rarely appear in predicates are only equal to themselves.
                    return ReferenceEquals(left, right);
            }
        }

        // Walks a chain of && / || with an explicit stack, left side first, so a long chain needs no deep stack.
        private bool JunctionsEqual(BinaryExpression left, BinaryExpression right)
        {
            Stack<(Expression Left, Expression Right)> pending = new();
            pending.Push((left, right));

            while (pending.TryPop(out (Expression Left, Expression Right) pair))
            {
                if (pair.Left.NodeType != pair.Right.NodeType || pair.Left.Type != pair.Right.Type)
                    return false;

                // A junction has no conversion, and its lifting follows from its method and type.
                if (pair.Left is BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse } leftBinary)
                {
                    BinaryExpression rightBinary = (BinaryExpression)pair.Right;
                    if (!Equals(leftBinary.Method, rightBinary.Method))
                        return false;

                    pending.Push((leftBinary.Right, rightBinary.Right));
                    pending.Push((leftBinary.Left, rightBinary.Left));
                }
                else if (!Equal(pair.Left, pair.Right))
                    return false;
            }

            return true;
        }

        private bool LambdaEqual(LambdaExpression left, LambdaExpression right)
        {
            if (left.Parameters.Count != right.Parameters.Count)
                return false;

            for (int i = 0; i < left.Parameters.Count; i++)
            {
                if (left.Parameters[i].Type != right.Parameters[i].Type)
                    return false;

                _parameters[left.Parameters[i]] = right.Parameters[i];
            }

            return Equal(left.Body, right.Body);
        }

        private bool AllEqual(ReadOnlyCollection<Expression> left, ReadOnlyCollection<Expression> right)
        {
            if (left.Count != right.Count)
                return false;

            for (int i = 0; i < left.Count; i++)
            {
                if (!Equal(left[i], right[i]))
                    return false;
            }

            return true;
        }

        private bool ConstantsEqual(object? left, object? right)
        {
            if (ReferenceEquals(left, right))
                return true;

            if (left is null || right is null)
                return false;

            if (!byValue)
                return left is ValueType or string && ValuesEqual(left, right);

            if (IsPlainSequence(left) && IsPlainSequence(right))
                return SequencesEqual((IEnumerable)left, (IEnumerable)right);

            if (left is IEnumerable and not ValueType || right is IEnumerable and not ValueType)
                return false;

            return ValuesEqual(left, right);
        }

        private static bool ValuesEqual(object? left, object? right)
        {
            return (left, right) switch
            {
                (DateTimeOffset l, DateTimeOffset r) => l.EqualsExact(r),
                (DateTime l, DateTime r) => l.Ticks == r.Ticks && l.Kind == r.Kind,
                (double l, double r) => BitConverter.DoubleToInt64Bits(l) == BitConverter.DoubleToInt64Bits(r),
                (float l, float r) => BitConverter.SingleToInt32Bits(l) == BitConverter.SingleToInt32Bits(r),
                (decimal l, decimal r) => l == r && l.Scale == r.Scale,
                _ => Equals(left, right),
            };
        }

        private static bool SequencesEqual(IEnumerable left, IEnumerable right)
        {
            IEnumerator leftEnumerator = left.GetEnumerator();
            IEnumerator rightEnumerator = right.GetEnumerator();

            try
            {
                while (true)
                {
                    bool leftHasNext = leftEnumerator.MoveNext();
                    bool rightHasNext = rightEnumerator.MoveNext();

                    if (leftHasNext != rightHasNext)
                        return false;

                    if (!leftHasNext)
                        return true;

                    if (!ValuesEqual(leftEnumerator.Current, rightEnumerator.Current))
                        return false;
                }
            }
            finally
            {
                (leftEnumerator as IDisposable)?.Dispose();
                (rightEnumerator as IDisposable)?.Dispose();
            }
        }
    }

    private sealed class HashingVisitor(int maxNodes) : ExpressionVisitor
    {
        private HashCode _hash;

        private int _remaining = maxNodes;

        internal int ToHashCode()
        {
            return _hash.ToHashCode();
        }

        [return: NotNullIfNotNull(nameof(node))]
        public override Expression? Visit(Expression? node)
        {
            if (node is null || _remaining == 0)
                return node;

            _remaining--;
            _hash.Add((int)node.NodeType);
            _hash.Add(node.Type);

            return base.Visit(node);
        }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            // Only values whose equality is value-based contribute, so the hash stays consistent
            // with both comparison modes. Sequences compared by content contribute their elements.
            if (node.Value is not null && IsPlainSequence(node.Value))
            {
                foreach (object? element in (IEnumerable)node.Value)
                    _hash.Add(element);
            }
            else if (node.Value is ValueType or string)
                _hash.Add(node.Value);

            return node;
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            _hash.Add(node.Member.Name);
            return base.VisitMember(node);
        }

        protected override Expression VisitMethodCall(MethodCallExpression node)
        {
            _hash.Add(node.Method.Name);
            return base.VisitMethodCall(node);
        }
    }
}
