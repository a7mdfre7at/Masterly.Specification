using System.Diagnostics.CodeAnalysis;

namespace Masterly.Specification;

/// <summary>
/// Fluent builder for creating specifications without defining classes.
/// </summary>
/// <typeparam name="T">The type of the object to which the specification is applied.</typeparam>
public class SpecificationBuilder<T>
{
    private ISpecification<T>? _specification;

    internal SpecificationBuilder()
    {
    }

    /// <summary>
    /// Starts the specification with a predicate.
    /// </summary>
    public SpecificationBuilder<T> Where(Expression<Func<T, bool>> predicate)
    {
        if (_specification is null)
            _specification = new ExpressionSpecification<T>(predicate);
        else
            _specification = _specification.And(new ExpressionSpecification<T>(predicate));

        return this;
    }

    /// <summary>
    /// Adds an AND condition to the specification.
    /// </summary>
    public SpecificationBuilder<T> And(Expression<Func<T, bool>> predicate)
    {
        EnsureStarted();
        _specification = _specification.And(new ExpressionSpecification<T>(predicate));
        return this;
    }

    /// <summary>
    /// Adds an AND condition with another specification.
    /// </summary>
    public SpecificationBuilder<T> And(ISpecification<T> specification)
    {
        EnsureStarted();
        _specification = _specification.And(specification);
        return this;
    }

    /// <summary>
    /// Adds an AND condition with another specification.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public SpecificationBuilder<T> And(Specification<T> specification)
    {
        return And((ISpecification<T>)specification);
    }

    /// <summary>
    /// Adds an OR condition to the specification.
    /// </summary>
    public SpecificationBuilder<T> Or(Expression<Func<T, bool>> predicate)
    {
        EnsureStarted();
        _specification = _specification.Or(new ExpressionSpecification<T>(predicate));
        return this;
    }

    /// <summary>
    /// Adds an OR condition with another specification.
    /// </summary>
    public SpecificationBuilder<T> Or(ISpecification<T> specification)
    {
        EnsureStarted();
        _specification = _specification.Or(specification);
        return this;
    }

    /// <summary>
    /// Adds an OR condition with another specification.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public SpecificationBuilder<T> Or(Specification<T> specification)
    {
        return Or((ISpecification<T>)specification);
    }

    /// <summary>
    /// Adds an AND NOT condition to the specification.
    /// </summary>
    public SpecificationBuilder<T> AndNot(Expression<Func<T, bool>> predicate)
    {
        EnsureStarted();
        _specification = _specification.AndNot(new ExpressionSpecification<T>(predicate));
        return this;
    }

    /// <summary>
    /// Adds an AND NOT condition with another specification.
    /// </summary>
    public SpecificationBuilder<T> AndNot(ISpecification<T> specification)
    {
        EnsureStarted();
        _specification = _specification.AndNot(specification);
        return this;
    }

    /// <summary>
    /// Adds an AND NOT condition with another specification.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public SpecificationBuilder<T> AndNot(Specification<T> specification)
    {
        return AndNot((ISpecification<T>)specification);
    }

    /// <summary>
    /// Negates the current specification.
    /// </summary>
    public SpecificationBuilder<T> Not()
    {
        EnsureStarted();
        _specification = _specification.Not();
        return this;
    }

    /// <summary>
    /// Adds an XOR condition to the specification.
    /// </summary>
    public SpecificationBuilder<T> Xor(Expression<Func<T, bool>> predicate)
    {
        EnsureStarted();
        _specification = _specification.Xor(new ExpressionSpecification<T>(predicate));
        return this;
    }

    /// <summary>
    /// Adds an XOR condition with another specification.
    /// </summary>
    public SpecificationBuilder<T> Xor(ISpecification<T> specification)
    {
        EnsureStarted();
        _specification = _specification.Xor(specification);
        return this;
    }

    /// <summary>
    /// Adds an XOR condition with another specification.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public SpecificationBuilder<T> Xor(Specification<T> specification)
    {
        return Xor((ISpecification<T>)specification);
    }

    /// <summary>
    /// Groups the current specification with parentheses (for clarity in complex expressions).
    /// </summary>
    public SpecificationBuilder<T> Group(Func<SpecificationBuilder<T>, SpecificationBuilder<T>> groupBuilder)
    {
        SpecificationBuilder<T> innerBuilder = new();
        SpecificationBuilder<T> result = groupBuilder(innerBuilder);
        ISpecification<T> innerSpec = result.Build();

        if (_specification is null)
            _specification = innerSpec;
        else
            _specification = _specification.And(innerSpec);

        return this;
    }

    /// <summary>
    /// Creates a grouped OR expression.
    /// </summary>
    public SpecificationBuilder<T> OrGroup(Func<SpecificationBuilder<T>, SpecificationBuilder<T>> groupBuilder)
    {
        EnsureStarted();
        SpecificationBuilder<T> innerBuilder = new();
        SpecificationBuilder<T> result = groupBuilder(innerBuilder);
        _specification = _specification.Or(result.Build());
        return this;
    }

    /// <summary>
    /// Builds the final specification.
    /// </summary>
    public ISpecification<T> Build()
    {
        return _specification ?? new AnySpecification<T>();
    }

    /// <summary>
    /// Implicitly converts the builder to a specification.
    /// </summary>
    public static implicit operator Specification<T>(SpecificationBuilder<T> builder)
    {
        return new ExpressionSpecification<T>(builder.Build().ToExpression());
    }

    [MemberNotNull(nameof(_specification))]
    private void EnsureStarted()
    {
        if (_specification is null)
            throw new InvalidOperationException("Specification not started. Call Where() first.");
    }
}
