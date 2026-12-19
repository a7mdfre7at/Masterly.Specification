namespace Masterly.Specification;

/// <summary>
/// The <c>&amp;</c>, <c>|</c>, <c>^</c> and <c>!</c> operators for values typed as
/// <see cref="ISpecification{T}"/>.
/// </summary>
/// <remarks>
/// <see cref="Specification{T}"/> defines these operators itself, but an operator declared on a
/// class does not apply to a variable typed as the interface, which is what <see cref="Spec.Where{T}"/>,
/// the property builders and every combinator return. These are extension operators, so they need
/// C# 14 or later in the calling project; earlier language versions keep using
/// <c>And</c>, <c>Or</c>, <c>Xor</c> and <c>Not</c>.
/// </remarks>
public static class SpecificationOperators
{
    extension<T>(ISpecification<T>)
    {
        /// <summary>
        /// Both specifications must be satisfied.
        /// </summary>
        public static ISpecification<T> operator &(ISpecification<T> left, ISpecification<T> right) => left.And(right);

        /// <summary>
        /// At least one of the specifications must be satisfied.
        /// </summary>
        public static ISpecification<T> operator |(ISpecification<T> left, ISpecification<T> right) => left.Or(right);

        /// <summary>
        /// Exactly one of the specifications must be satisfied.
        /// </summary>
        public static ISpecification<T> operator ^(ISpecification<T> left, ISpecification<T> right) => left.Xor(right);

        /// <summary>
        /// The specification must not be satisfied.
        /// </summary>
        public static ISpecification<T> operator !(ISpecification<T> specification) => specification.Not();
    }
}
