using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;

namespace Masterly.Specification;

/// <summary>
/// Lets a recursive walk over an expression tree survive any depth: when the current thread's stack runs
/// low, the walk continues on a dedicated thread with a large stack while the caller waits. It never borrows
/// a thread-pool thread, so it cannot hang when the pool is exhausted.
/// </summary>
internal static class StackGuard
{
    private const int StackSize = 16 * 1024 * 1024;

    // The stack the expression compiler and interpreter may use below the probe of a walk that calls them.
    private const int CompilerReserve = 64 * 1024;

    // The stack the expression compiler takes per level of a tree, with a margin. Its branch emitter
    // (EmitExpressionAndBranch) recurses once per level with no stack guard: an alternating && / || chain measured
    // 176 bytes a level, so StackGuard's usual thread overflowed at about 95,000 levels. The frames are larger while the
    // runtime has not optimized the framework's code yet, or is measuring it to: 512 bytes were then not enough.
    private const int CompilerStackPerLevel = 1024;

    // The same for the interpreter's compiler, whose frames are larger: without optimization an arithmetic chain took
    // more than 1,536 bytes a level. A stack that is too small does not overflow: the stack guard of System.Linq.Expressions
    // continues on the thread pool, which hangs when the pool is exhausted.
    private const int InterpreterStackPerLevel = 2048;

    // The same for Expression.ToString(), which has no stack guard: at most 256 bytes a level without optimization.
    private const int WriterStackPerLevel = 512;

    // The deepest tree that is interpreted or written on the caller's thread.
    private const int ShallowDepth = 128;

    // The largest stack a compile asks for. A deeper tree is compiled in parts (ExpressionPartitioner), which bounds the
    // depth of each part along its operators, in nested lambdas too; only a subtree that stays whole could need more.
    private const int MaxStackSize = 256 * 1024 * 1024;

    internal static bool HasSufficientStack()
    {
        return RuntimeHelpers.TryEnsureSufficientExecutionStack();
    }

    /// <summary>
    /// Like <see cref="HasSufficientStack"/>, with room for the expression compiler or interpreter left over.
    /// Their own stack guard checks the same limit deeper in the call and continues on the thread pool, which
    /// hangs when the pool is exhausted; a walk that compiles or interprets expressions probes with this so
    /// that it moves to a large stack first.
    /// </summary>
    internal static bool HasSufficientStackForCompiler()
    {
        return HasSufficientStackBeyond([], CompilerReserve);
    }

    // Takes the room in steps no larger than what a successful probe guarantees, so probing cannot overflow the stack.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasSufficientStackBeyond(Span<byte> taken, int room)
    {
        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
            return false;

        if (room <= 0)
            return true;

        Span<byte> step = stackalloc byte[CompilerReserve];
        return HasSufficientStackBeyond(step, room - CompilerReserve);
    }

    /// <summary>
    /// Compiles an expression on a dedicated thread, as <see cref="RunOnEmptyStack"/> would, with a stack large
    /// enough for the depth of its tree when that is deeper than the usual thread can compile. A tree of more than
    /// <see cref="ExpressionPartitioner.Threshold"/> nodes, or one deep enough to leave more than
    /// <see cref="ExpressionPartitioner.PendingLimit"/> values pending, is compiled in parts, so that no generated method
    /// has a frame too large for the stack of the thread that calls the delegate.
    /// </summary>
    internal static TDelegate Compile<TDelegate>(Expression<TDelegate> expression)
    {
        DepthMeter meter = new();
        meter.Visit(expression);

        // A part takes its own copy of the parameters, so a tree that assigns one is compiled whole.
        // A tree no deeper than the limit cannot leave more values than that pending, and is not walked again.
        bool bySize = meter.Count > ExpressionPartitioner.Threshold;
        bool partition = (bySize || meter.MaxDepth > ExpressionPartitioner.PendingLimit) && !meter.AssignsParameter;
        return RunOnStack(static s => (s.partition ? ExpressionPartitioner.Partition(s.expression, s.bySize) : s.expression).Compile(),
            (expression, partition, bySize), StackFor(meter.MaxDepth, CompilerStackPerLevel));
    }

    /// <summary>
    /// Compiles an expression for the interpreter. The interpreter's compiler recurses once per level of the tree and
    /// its own stack guard continues on the thread pool, so a tree that is not shallow, or that the caller's stack has no
    /// room for, is compiled on a dedicated thread with a stack sized for its depth, as <see cref="Compile{TDelegate}"/>
    /// does. One too deep for the largest stack goes to the expression compiler instead, which takes it in parts.
    /// </summary>
    internal static TDelegate Interpret<TDelegate>(Expression<TDelegate> expression)
    {
        DepthMeter meter = new();
        meter.Visit(expression);
        if (meter.MaxDepth <= ShallowDepth
            && HasSufficientStackBeyond([], Math.Max(CompilerReserve, meter.MaxDepth * InterpreterStackPerLevel)))
        {
            return expression.Compile(preferInterpretation: true);
        }

        return meter.MaxDepth > MaxStackSize / InterpreterStackPerLevel
            ? Compile(expression)
            : RunOnStack(static e => e.Compile(preferInterpretation: true), expression,
                StackFor(meter.MaxDepth, InterpreterStackPerLevel));
    }

    /// <summary>
    /// Returns <see cref="Expression.ToString"/> of an expression. Its writer recurses once per level of the tree with no
    /// stack guard, so a tree deeper than the room <see cref="HasSufficientStack"/> leaves, which the caller has checked,
    /// is written on a dedicated thread with a stack sized for its depth, as <see cref="Compile{TDelegate}"/> does.
    /// </summary>
    internal static string ToText(Expression expression)
    {
        DepthMeter meter = new();
        meter.Visit(expression);
        if (meter.MaxDepth <= ShallowDepth)
            return expression.ToString();

        return RunOnStack(static e => e.ToString(), expression, StackFor(meter.MaxDepth, WriterStackPerLevel));
    }

    private static int StackFor(int depth, int perLevel)
    {
        return (int)Math.Clamp((long)depth * perLevel, StackSize, MaxStackSize);
    }

    internal static TResult RunOnEmptyStack<TState, TResult>(Func<TState, TResult> action, TState state)
    {
        return RunOnStack(action, state, StackSize);
    }

    private static TResult RunOnStack<TState, TResult>(Func<TState, TResult> action, TState state, int stackSize)
    {
        TResult result = default!;
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                result = action(state);
            }
            catch (Exception exception)
            {
                failure = ExceptionDispatchInfo.Capture(exception);
            }
        }, stackSize);

        thread.Start();
        thread.Join();
        failure?.Throw();
        return result;
    }

    private sealed class DepthMeter : ExpressionVisitor
    {
        // The parameters of every lambda in the tree: a part of a nested lambda takes those of the lambdas around it too.
        private readonly HashSet<ParameterExpression> _parameters = [];

        private int _depth;

        internal bool AssignsParameter { get; private set; }

        internal int MaxDepth { get; private set; }

        internal int Count { get; private set; }

        public override Expression? Visit(Expression? node)
        {
            Count++;
            MaxDepth = Math.Max(MaxDepth, ++_depth);
            AssignsParameter |= node switch
            {
                BinaryExpression { Left: ParameterExpression target } binary => IsAssignment(binary.NodeType) && _parameters.Contains(target),
                UnaryExpression { Operand: ParameterExpression target } unary => IsAssignment(unary.NodeType) && _parameters.Contains(target),
                _ => false
            };

            Expression? result = HasSufficientStack() ? base.Visit(node) : RunOnEmptyStack(base.Visit, node);
            _depth--;
            return result;
        }

        protected override Expression VisitLambda<TDelegate>(Expression<TDelegate> node)
        {
            _parameters.UnionWith(node.Parameters);
            return base.VisitLambda(node);
        }

        // Assign, and the compound assignments, increments and decrements, which ExpressionType numbers together.
        private static bool IsAssignment(ExpressionType type) =>
            type is ExpressionType.Assign or >= ExpressionType.AddAssign and <= ExpressionType.PostDecrementAssign;
    }
}
