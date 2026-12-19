namespace Masterly.Specification;

/// <summary>
/// Evaluates a chain of <c>AndThen</c> / <c>OrElse</c>. <c>a.AndThen(...).OrElse(...)...</c> nests on the left: following
/// that spine in a loop and folding the operands from the innermost out keeps a chain of any length off the call stack.
/// The operands are evaluated, and their factories called, in the same order as by recursion.
/// </summary>
internal static class LazyChain
{
    internal static bool IsSatisfiedBy<T>(ISpecification<T> chain, T obj)
    {
        Stack<(bool And, Func<ISpecification<T>> SecondFactory)> links = Spine(chain, out ISpecification<T> innermost);
        bool result = innermost.IsSatisfiedBy(obj);
        while (links.TryPop(out (bool And, Func<ISpecification<T>> SecondFactory) link))
        {
            // AndThen stops at false and OrElse at true.
            if (result == link.And)
                result = link.SecondFactory().IsSatisfiedBy(obj);
        }

        return result;
    }

    internal static Expression<Func<T, bool>> ToExpression<T>(ISpecification<T> chain)
    {
        Stack<(bool And, Func<ISpecification<T>> SecondFactory)> links = Spine(chain, out ISpecification<T> innermost);
        Expression<Func<T, bool>> expression = innermost.ToExpression();
        while (links.TryPop(out (bool And, Func<ISpecification<T>> SecondFactory) link))
        {
            Expression<Func<T, bool>> second = link.SecondFactory().ToExpression();
            expression = link.And ? expression.And(second) : expression.Or(second);
        }

        return expression;
    }

    private static Stack<(bool And, Func<ISpecification<T>> SecondFactory)> Spine<T>(ISpecification<T> chain, out ISpecification<T> innermost)
    {
        Stack<(bool And, Func<ISpecification<T>> SecondFactory)> links = new();
        innermost = chain;
        while (true)
        {
            switch (innermost)
            {
                case LazyAndSpecification<T> and:
                    links.Push((true, and.SecondFactory));
                    innermost = and.First;
                    continue;
                case LazyOrSpecification<T> or:
                    links.Push((false, or.SecondFactory));
                    innermost = or.First;
                    continue;
            }

            return links;
        }
    }
}
