namespace Masterly.Specification;

/// <summary>
/// Builder for conditional specifications.
/// </summary>
public class ConditionalSpecificationBuilder<T>
{
    private readonly ISpecification<T>? _baseSpec;
    private readonly Func<T, bool> _condition;
    private readonly ISpecification<T> _whenTrue;

    internal ConditionalSpecificationBuilder(ISpecification<T>? baseSpec, Func<T, bool> condition, ISpecification<T> whenTrue)
    {
        _baseSpec = baseSpec;
        _condition = condition;
        _whenTrue = whenTrue;
    }

    /// <summary>
    /// Specifies the specification to apply when the condition is false.
    /// </summary>
    public ISpecification<T> Otherwise(ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        ConditionalSpecification<T> conditional = new(_condition, _whenTrue, specification);
        return _baseSpec is null ? conditional : _baseSpec.And(conditional);
    }

    /// <summary>
    /// Uses AnySpecification when the condition is false (always passes).
    /// </summary>
    public ISpecification<T> OtherwisePass()
    {
        return Otherwise(new AnySpecification<T>());
    }

    /// <summary>
    /// Uses NoneSpecification when the condition is false (always fails).
    /// </summary>
    public ISpecification<T> OtherwiseFail()
    {
        return Otherwise(new NoneSpecification<T>());
    }
}
