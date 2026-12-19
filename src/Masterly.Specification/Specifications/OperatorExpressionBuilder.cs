namespace Masterly.Specification;

/// <summary>
/// Builds the expression of the library's own operators (those that implement <see cref="IExpressionOperator{T}"/>)
/// with explicit stacks. A chain built one operand at a time nests one object per operand, and each operator calling its
/// operands' <c>ToExpression()</c> recursively would overflow the stack on a long chain; here every operand that is not
/// one of these operators has its <c>ToExpression()</c> called in a flat loop, in the order the recursion called them.
/// </summary>
internal static class OperatorExpressionBuilder
{
    // A run of And or Or longer than this is joined as a balanced tree, so the expression compiler, whose emit recursion
    // has no stack guard, can compile it; shorter runs keep the left-deep expression they always had.
    private const int BalancedRunLength = 1000;

    internal static Expression<Func<T, bool>> Build<T>(IExpressionOperator<T> root)
    {
        // An operand that is not one of these operators may still build with one (a user-defined subclass of And), so a
        // chain of them recurses through here; it continues on a large stack once this one runs low.
        if (!StackGuard.HasSufficientStack())
            return StackGuard.RunOnEmptyStack(static r => Build(r), root);

        // An entry is an operand whose expression is still to be built, or, with an operand count, an operator whose
        // operands' expressions are on top of the results, the one built last on top.
        Stack<(ISpecification<T> Specification, int OperandCount)> pending = new();
        // Each result with the number of operands it was built from, so that composing a small part with a large one
        // rebinds the small one: a chain nested on the right then builds in linear time, as one nested on the left does.
        Stack<(Expression<Func<T, bool>> Expression, int Operands)> results = new();
        Expand(root);

        while (pending.TryPop(out (ISpecification<T> Specification, int OperandCount) entry))
        {
            if (entry.OperandCount > 0)
                results.Push(Combine((IExpressionOperator<T>)entry.Specification, entry.OperandCount, results));
            // Only the library's own types are expanded: a user-defined subclass may override ToExpression().
            else if (LibrarySpecification.IsDeclaredBy(entry.Specification) && entry.Specification is IExpressionOperator<T> nested)
                Expand(nested);
            else
                results.Push((entry.Specification.ToExpression(), 1));
        }

        return results.Pop().Expression;

        void Expand(IExpressionOperator<T> specification)
        {
            IReadOnlyList<ISpecification<T>> operands = Operands(specification);
            pending.Push((specification, operands.Count));
            // The operand pushed last is built first.
            for (int i = 0; i < operands.Count; i++)
                pending.Push((operands[specification.BuildsLastOperandFirst ? i : operands.Count - 1 - i], 0));
        }
    }

    /// <summary>
    /// The operands of an operator. <c>a.And(b).And(c)...</c> nests on the left; the whole run of the library's own And
    /// (or Or) is returned as the operands of one, read in a loop so that a chain of any length stays off the call stack.
    /// Only the library's own operators are unwrapped: a user-defined subclass is a specification in its own right.
    /// </summary>
    internal static IReadOnlyList<ISpecification<T>> Operands<T>(ISpecificationOperator<T> specification)
    {
        if (!specification.IsAssociative || specification is not CompositeSpecification<T> junction)
            return specification.Operands;

        Stack<ISpecification<T>> rights = new();
        rights.Push(junction.Right);
        ISpecification<T> current = junction.Left;
        while (current is CompositeSpecification<T> link && link is ISpecificationOperator<T> nested
            && nested.Kind == specification.Kind && LibrarySpecification.IsDeclaredBy(current))
        {
            rights.Push(link.Right);
            current = link.Left;
        }

        return [current, .. rights];
    }

    private static (Expression<Func<T, bool>>, int) Combine<T>(IExpressionOperator<T> specification, int operandCount,
        Stack<(Expression<Func<T, bool>> Expression, int Operands)> results)
    {
        (Expression<Func<T, bool>> Expression, int Operands)[] built = new (Expression<Func<T, bool>>, int)[operandCount];
        for (int i = 0; i < built.Length; i++)
            built[specification.BuildsLastOperandFirst ? i : built.Length - 1 - i] = results.Pop();

        if (built.Length == 1)
            return (specification.Combine([built[0].Expression], false), built[0].Operands);

        // Joining the halves of a long run walks each one, up to BalancedRunLength deep, so it runs on an empty
        // stack: the caller's may be nearly used up, as Scorecard leaves it before it evaluates a chain as a whole.
        return built.Length > BalancedRunLength
            ? StackGuard.RunOnEmptyStack(static s => Join(s.specification, s.built, 0, s.built.Length), (specification, built))
            : Join(specification, built, 0, built.Length);
    }

    // Left-deep, as ((a && b) && c) && d, unless the run is long; then halved until the parts are short enough, as
    // (a && b) && (c && d). Both evaluate the operands left to right and stop at the same one.
    private static (Expression<Func<T, bool>>, int) Join<T>(IExpressionOperator<T> specification,
        (Expression<Func<T, bool>> Expression, int Operands)[] operands, int start, int count)
    {
        if (count > BalancedRunLength)
        {
            int half = count / 2;
            return Pair(specification, Join(specification, operands, start, count - half), Join(specification, operands, start + count - half, half));
        }

        (Expression<Func<T, bool>> Expression, int Operands) result = operands[start];
        for (int i = start + 1; i < start + count; i++)
            result = Pair(specification, result, operands[i]);

        return result;
    }

    private static (Expression<Func<T, bool>>, int) Pair<T>(IExpressionOperator<T> specification,
        (Expression<Func<T, bool>> Expression, int Operands) left, (Expression<Func<T, bool>> Expression, int Operands) right)
    {
        return (specification.Combine([left.Expression, right.Expression], left.Operands < right.Operands), left.Operands + right.Operands);
    }
}
