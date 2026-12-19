namespace Masterly.Specification;

/// <summary>
/// Splits a large expression into parts compiled as delegates of their own, for the in-memory compile path only. The JIT
/// gives a generated method's temporaries their own stack slots once there are many of them, so a whole Xor chain or
/// <c>cond ? 1 : 0</c> sum of 100,000 operands compiled as one method needed a frame of over 1 MB when it was called.
/// The frame also grows with the number of values left pending on the evaluation stack while an operand is evaluated,
/// whatever the size of the tree: in <c>a != (b != (c != ...))</c> with branches below, every pending value is spilled
/// again at every join, so a right-nested Xor chain of 400 operands needed more than 1 MB. A subtree that would leave
/// more than <see cref="PendingLimit"/> values pending in its method is therefore made a part as well.
/// A part replaces a subtree with a call to its delegate, taking the lambda's own parameters, so it is evaluated
/// exactly when and as often as the subtree was, in the same order and with the same short-circuiting. Parts along the
/// left operands run one after another, each taking the value of the one before, because a part that called the one before
/// it kept its frame on the stack meanwhile: a sum of 100,000 operands then needed 1.5 MB on net8.0 for Linux. The body of a
/// nested lambda compiled with the tree (the predicate of <c>Enumerable.Any</c>) is partitioned the same way, its parts
/// taking the parameters of the enclosing lambdas too; a quoted lambda stays as written.
/// </summary>
internal static class ExpressionPartitioner
{
    // A tree of up to this many nodes is compiled as one method, as it always was.
    internal const int Threshold = 10000;

    // A subtree is made a part once it holds more nodes than this. Measured on a Xor chain of 100,000 operands: parts
    // of this size run on a 256 KB stack, parts four times as large do not.
    private const int PartSize = 1000;

    // The most values one generated method leaves pending on the evaluation stack; a tree deeper than this is walked for
    // them whatever its size. Measured on right-nested Xor chains of 6,000 operands, in stack per operand on net8.0 /
    // net11.0 (net10.0 as net11.0): 16 / 14 bytes at 8, 17 / 12 at 10, 21 / 11 at 12, 40 / 10 at 16, 144 / 44 at 24;
    // compiled whole, 612 / 321 bytes, and 3 KB per operand at 400 operands.
    internal const int PendingLimit = 10;

    /// <summary>
    /// Cuts the subtrees that would leave more than <see cref="PendingLimit"/> values pending into parts, and with
    /// <paramref name="bySize"/> also those of more than <see cref="PartSize"/> nodes.
    /// </summary>
    internal static Expression<TDelegate> Partition<TDelegate>(Expression<TDelegate> lambda, bool bySize)
    {
        return lambda.Update(Partition(lambda.Body, lambda.Parameters, bySize), lambda.Parameters);
    }

    // Partitions the body of a lambda whose parameters, with those of the lambdas around it, are in scope: a part takes
    // all of them, so that it can read the parameters of the enclosing lambdas as well as its own.
    private static Expression Partition(Expression body, IReadOnlyList<ParameterExpression> scope, bool bySize)
    {
        NestedLambdaPartitioner nested = new(scope, bySize);
        // An entry is a node to expand, or with Ready set, a node whose children's results are on top of the results.
        // A result's Pending is the most values its subtree leaves pending on the evaluation stack at any point.
        Stack<(Expression Node, bool Ready)> pending = new();
        // Its Parts, when not null, run before the node and leave their value in a variable it reads first of all.
        Stack<(Expression Node, int Size, int Pending, PartSequence? Parts)> results = new();
        pending.Push((body, false));

        while (pending.TryPop(out (Expression Node, bool Ready) entry))
        {
            Expression[]? children = Children(entry.Node);
            if (children is null)
            {
                Expression whole = nested.Visit(entry.Node)!;
                results.Push((whole, NodeCounter.Count(whole), 0, null));
                continue;
            }

            if (!entry.Ready)
            {
                pending.Push((entry.Node, true));
                for (int i = children.Length - 1; i >= 0; i--)
                    pending.Push((children[i], false));

                continue;
            }

            Expression[] built = new Expression[children.Length];
            int size = 1;
            int depth = 0;
            PartSequence? leading = null;
            for (int i = built.Length - 1; i >= 0; i--)
            {
                (Expression node, int childSize, int childPending, PartSequence? parts) = results.Pop();

                // Only the first child is evaluated before everything else in this node, so only its parts may move up.
                if (i == 0)
                    leading = parts;
                else if (parts is not null)
                    node = parts.RunBefore(node);

                // The right operand of an operator that evaluates both is evaluated with the left one pending.
                if (i == 1 && entry.Node is BinaryExpression { NodeType: not (ExpressionType.AndAlso or ExpressionType.OrElse) })
                    childPending++;

                if (childPending > PendingLimit && !node.Type.IsByRefLike)
                {
                    Delegate part = Expression.Lambda(node, scope).Compile();
                    node = Expression.Invoke(Expression.Constant(part), scope);
                    (childSize, childPending) = (1, 0);
                }

                built[i] = node;
                size += childSize;
                depth = Math.Max(depth, childPending);
            }

            Expression rebuilt = entry.Node switch
            {
                BinaryExpression binary => binary.Update(built[0], binary.Conversion, built[1]),
                UnaryExpression unary => unary.Update(built[0]),
                _ => ((ConditionalExpression)entry.Node).Update(built[0], built[1], built[2])
            };

            if (bySize && size > PartSize && entry.Node != body && !rebuilt.Type.IsByRefLike)
            {
                leading ??= new PartSequence(scope);
                rebuilt = leading.Add(rebuilt);
                (size, depth) = (1, 0);
            }

            results.Push((rebuilt, size, depth, leading));
        }

        (Expression result, _, _, PartSequence? first) = results.Pop();
        return first is null ? result : first.RunBefore(result);
    }

    // The children of a node a part may be cut below: operators that declare no variables and assign nothing, so a
    // subtree below them reads no variable but the lambda's parameters. Null for any other node, which stays whole.
    private static Expression[]? Children(Expression node)
    {
        return node switch
        {
            BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.OrElse or ExpressionType.And
                or ExpressionType.Or or ExpressionType.ExclusiveOr or ExpressionType.Equal or ExpressionType.NotEqual
                or ExpressionType.LessThan or ExpressionType.LessThanOrEqual or ExpressionType.GreaterThan
                or ExpressionType.GreaterThanOrEqual or ExpressionType.Add or ExpressionType.AddChecked
                or ExpressionType.Subtract or ExpressionType.SubtractChecked or ExpressionType.Multiply
                or ExpressionType.MultiplyChecked or ExpressionType.Divide or ExpressionType.Modulo } binary =>
                [binary.Left, binary.Right],
            UnaryExpression { NodeType: ExpressionType.Not or ExpressionType.Negate or ExpressionType.Convert
                or ExpressionType.ConvertChecked } unary => [unary.Operand],
            ConditionalExpression conditional => [conditional.Test, conditional.IfTrue, conditional.IfFalse],
            _ => null
        };
    }

    // Parts that run one after another, each reading the value of the one before it from a variable.
    private sealed class PartSequence(IReadOnlyList<ParameterExpression> scope)
    {
        private readonly List<ParameterExpression> _variables = [];
        private readonly List<Expression> _steps = [];

        // Compiles a node as the next part and returns the variable that holds its value.
        internal ParameterExpression Add(Expression node)
        {
            ParameterExpression[] parameters = _variables.Count == 0 ? [.. scope] : [_variables[^1], .. scope];
            Delegate part = Expression.Lambda(node, parameters).Compile();
            if (_variables.Count == 0 || _variables[^1].Type != node.Type)
                _variables.Add(Expression.Variable(node.Type));

            _steps.Add(Expression.Assign(_variables[^1], Expression.Invoke(Expression.Constant(part), parameters)));
            return _variables[^1];
        }

        // The node with the parts it depends on evaluated first.
        internal Expression RunBefore(Expression node) => Expression.Block(node.Type, _variables, [.. _steps, node]);
    }

    // Partitions the body of every lambda in a node that stays whole, such as the lambda of Enumerable.Any, which is
    // compiled as a method of its own: its parts take the parameters of the enclosing lambdas too. A quoted lambda is a
    // value (an argument of a Queryable method, or an expression read as such) and stays as written, and so does a lambda
    // inside a block or a catch, whose variables a part could not see.
    private sealed class NestedLambdaPartitioner(IReadOnlyList<ParameterExpression> scope, bool bySize) : ExpressionVisitor
    {
        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node) =>
            node.Update(Partition(node.Body, [.. scope.Union(node.Parameters)], bySize), node.Parameters);

        protected override Expression VisitUnary(UnaryExpression node) =>
            node.NodeType == ExpressionType.Quote ? node : base.VisitUnary(node);

        protected override Expression VisitBlock(BlockExpression node) => node;

        protected override CatchBlock VisitCatchBlock(CatchBlock node) => node;
    }

    private sealed class NodeCounter : ExpressionVisitor
    {
        private int _count;

        internal static int Count(Expression node)
        {
            NodeCounter counter = new();
            counter.Visit(node);
            return counter._count;
        }

        public override Expression? Visit(Expression? node)
        {
            _count++;
            return StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(base.Visit, node);
        }
    }
}
