namespace Masterly.Specification;

/// <summary>
/// Extension methods that attach descriptive metadata to specifications.
/// </summary>
public static class SpecificationNamingExtensions
{
    /// <summary>
    /// Gives the specification a business name.
    /// </summary>
    public static NamedSpecification<T> Named<T>(this ISpecification<T> specification, string name)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (specification is NamedSpecification<T> named)
            return new NamedSpecification<T>(Decorated(named), name, named.Message, named.Code);

        return new NamedSpecification<T>(specification, name);
    }

    /// <summary>
    /// Sets the message reported when the specification is not satisfied.
    /// </summary>
    public static NamedSpecification<T> WithMessage<T>(this ISpecification<T> specification, string message)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (specification is NamedSpecification<T> named)
            return new NamedSpecification<T>(Decorated(named), named.Name, message, named.Code);

        return new NamedSpecification<T>(specification, null, message);
    }

    /// <summary>
    /// Sets the machine-readable code reported when the specification is not satisfied.
    /// </summary>
    public static NamedSpecification<T> WithCode<T>(this ISpecification<T> specification, string code)
    {
        ArgumentNullException.ThrowIfNull(specification);

        if (specification is NamedSpecification<T> named)
            return new NamedSpecification<T>(Decorated(named), named.Name, named.Message, code);

        return new NamedSpecification<T>(specification, null, null, code);
    }

    /// <summary>
    /// Returns the specification as a <see cref="Specification{T}"/>, which enables the
    /// <c>&amp;</c>, <c>|</c>, <c>^</c> and <c>!</c> operators and the implicit conversion to an expression.
    /// </summary>
    public static Specification<T> AsSpecification<T>(this ISpecification<T> specification)
    {
        ArgumentNullException.ThrowIfNull(specification);

        return specification as Specification<T> ?? new ExpressionSpecification<T>(specification.ToExpression());
    }

    // A new name replaces the old one, except that of a user-defined subclass with an expression of its own: unwrapped,
    // its rule would be lost.
    private static ISpecification<T> Decorated<T>(NamedSpecification<T> named)
    {
        return LibrarySpecification.ProvidesExpressionOf(named) ? named.Inner : named;
    }
}
