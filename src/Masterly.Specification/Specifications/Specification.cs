using System.Runtime.CompilerServices;

namespace Masterly.Specification;

/// <summary>
/// Represents the base class for specifications.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public abstract class Specification<T> : ISpecification<T>
{
    private CompiledExpression? _compiled;

    /// <summary>
    /// Returns a <see cref="bool"/> value which indicates whether the specification
    /// is satisfied by the given object.
    /// </summary>
    /// <remarks>
    /// The expression is compiled on first use and the delegate is reused for as long as
    /// <see cref="ToExpression"/> keeps returning a structurally identical tree.
    /// </remarks>
    /// <param name="obj">The object to which the specification is applied.</param>
    /// <returns>True if the specification is satisfied, otherwise false.</returns>
    public virtual bool IsSatisfiedBy(T obj)
    {
        return GetCompiledPredicate()(obj);
    }

    /// <summary>
    /// Gets the LINQ expression which represents the current specification.
    /// </summary>
    /// <returns>The LINQ expression.</returns>
    public abstract Expression<Func<T, bool>> ToExpression();

    /// <summary>
    /// Implicitly converts a specification to expression.
    /// </summary>
    /// <param name="specification"></param>
    public static implicit operator Expression<Func<T, bool>>(Specification<T> specification)
    {
        return ((ISpecification<T>)specification).ToExpression();
    }

    /// <summary>
    /// Combines two specifications so that both must be satisfied.
    /// </summary>
    public static Specification<T> operator &(Specification<T> left, Specification<T> right)
    {
        return new AndSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that both must be satisfied.
    /// </summary>
    public static Specification<T> operator &(Specification<T> left, ISpecification<T> right)
    {
        return new AndSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that both must be satisfied.
    /// </summary>
    public static Specification<T> operator &(ISpecification<T> left, Specification<T> right)
    {
        return new AndSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that at least one must be satisfied.
    /// </summary>
    public static Specification<T> operator |(Specification<T> left, Specification<T> right)
    {
        return new OrSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that at least one must be satisfied.
    /// </summary>
    public static Specification<T> operator |(Specification<T> left, ISpecification<T> right)
    {
        return new OrSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that at least one must be satisfied.
    /// </summary>
    public static Specification<T> operator |(ISpecification<T> left, Specification<T> right)
    {
        return new OrSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that exactly one must be satisfied.
    /// </summary>
    public static Specification<T> operator ^(Specification<T> left, Specification<T> right)
    {
        return new XorSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that exactly one must be satisfied.
    /// </summary>
    public static Specification<T> operator ^(Specification<T> left, ISpecification<T> right)
    {
        return new XorSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Combines two specifications so that exactly one must be satisfied.
    /// </summary>
    public static Specification<T> operator ^(ISpecification<T> left, Specification<T> right)
    {
        return new XorSpecification<T>(NotNull(left), NotNull(right));
    }

    /// <summary>
    /// Negates a specification.
    /// </summary>
    public static Specification<T> operator !(Specification<T> specification)
    {
        return new NotSpecification<T>(NotNull(specification));
    }

    /// <summary>
    /// Returns the compiled form of <see cref="ToExpression"/>, recompiling only when the expression changed.
    /// </summary>
    internal Func<T, bool> GetCompiledPredicate()
    {
        // Through the interface, as every other reader asks: a subclass may implement that again instead of overriding.
        Expression<Func<T, bool>> expression = ((ISpecification<T>)this).ToExpression();
        CompiledExpression? compiled = Volatile.Read(ref _compiled);

        // Concurrent callers may each compile once; whichever write lands last is as valid as the others.
        if (compiled is null || !compiled.Matches(expression))
        {
            // Compiled on StackGuard's dedicated thread: when a deep tree runs the caller's stack low, the
            // BCL compiler would otherwise continue on the thread pool and wait, which hangs a saturated pool.
            compiled = new CompiledExpression(expression,
                StackGuard.Compile(SpanCallNormalizer.NormalizeNullSafe(expression)));
            Volatile.Write(ref _compiled, compiled);
        }

        return compiled.Predicate;
    }

    private static ISpecification<T> NotNull(ISpecification<T>? specification,
        [CallerArgumentExpression(nameof(specification))] string? name = null)
    {
        return specification ?? throw new ArgumentNullException(name);
    }

    private sealed class CompiledExpression(Expression<Func<T, bool>> source, Func<T, bool> predicate)
    {
        private readonly Expression<Func<T, bool>> _expression = source;

        internal Func<T, bool> Predicate { get; } = predicate;

        // Strict comparison: captured objects must be the same instances, so the delegate
        // reads exactly the state a fresh compilation would read.
        internal bool Matches(Expression<Func<T, bool>> expression)
        {
            return ReferenceEquals(_expression, expression)
                || ExpressionEqualityComparer.AreEqual(_expression, expression, false);
        }
    }
}
