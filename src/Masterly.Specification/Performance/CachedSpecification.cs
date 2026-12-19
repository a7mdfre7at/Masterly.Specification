namespace Masterly.Specification;

/// <summary>
/// A specification wrapper that caches the compiled expression for improved performance.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class CachedSpecification<T> : Specification<T>, ISpecificationWrapper<T>
{
    private readonly ISpecification<T> _innerSpecification;
    private readonly Lazy<Func<T, bool>> _compiledExpression;
    private readonly Expression<Func<T, bool>> _expression;
    private readonly bool _evaluatesSnapshot;

    public CachedSpecification(ISpecification<T> specification)
    {
        _innerSpecification = specification ?? throw new ArgumentNullException(nameof(specification));
        _expression = specification.ToExpression();
        _evaluatesSnapshot = LibrarySpecification.EvaluatesOperandsOf(this);
        // Compiled on StackGuard's dedicated thread, for the reason given in Specification<T>.GetCompiledPredicate.
        _compiledExpression = new(() => StackGuard.Compile(SpanCallNormalizer.NormalizeNullSafe(_expression)));
    }

    /// <summary>
    /// Gets the compiled delegate for direct invocation.
    /// </summary>
    // A subclass that overrides ToExpression() alone is evaluated as that says.
    public Func<T, bool> CompiledPredicate => _evaluatesSnapshot ? _compiledExpression.Value : GetCompiledPredicate();

    // The inner specification is followed only while it still produces the snapshot; once it has
    // changed, the snapshot itself is what this specification evaluates.
    ISpecification<T> ISpecificationWrapper<T>.Inner =>
        ExpressionEqualityComparer.AreEqual(_innerSpecification.ToExpression(), _expression, false)
            ? _innerSpecification
            : new ExpressionSpecification<T>(_expression);

    public override bool IsSatisfiedBy(T obj)
    {
        return CompiledPredicate(obj);
    }

    public override Expression<Func<T, bool>> ToExpression()
    {
        return _expression;
    }
}
