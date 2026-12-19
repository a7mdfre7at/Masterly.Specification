using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Tells the library's own specifications from user-defined subclasses of them. A subclass may override
/// <see cref="ISpecification{T}.ToExpression"/>, and then means what that says rather than what its operands say.
/// </summary>
internal static class LibrarySpecification
{
    /// <summary>Whether the library declares the class of a specification.</summary>
    internal static bool IsDeclaredBy<T>(ISpecification<T> specification)
    {
        return IsLibraryType(specification.GetType());
    }

    /// <summary>
    /// Whether the library builds the expression of a specification: it declares the class, or a user-defined subclass
    /// leaves <see cref="ISpecification{T}.ToExpression"/> as it is.
    /// </summary>
    internal static bool ProvidesExpressionOf<T>(ISpecification<T> specification)
    {
        return IsDeclaredBy(specification) || IsLibraryType(ExpressionDeclaringType(specification));
    }

    /// <summary>
    /// Whether the library's own <see cref="ISpecification{T}.IsSatisfiedBy"/> of a specification reads its operands. It
    /// follows the expression instead when a user-defined subclass overrides <see cref="ISpecification{T}.ToExpression"/>
    /// alone. A class that writes both members has chosen its in-memory form, which may call the base one and whose
    /// expression may run in a database only. The answer uses reflection and never changes for an object, so the
    /// specifications that need it on every evaluation ask once, in their constructor.
    /// </summary>
    internal static bool EvaluatesOperandsOf<T>(ISpecification<T> specification)
    {
        if (IsDeclaredBy(specification))
            return true;

        Type declaringType = ExpressionDeclaringType(specification);
        return IsLibraryType(declaringType) || DeclaresEvaluation<T>(declaringType);
    }

    // The delegate is bound to the method a call through the interface runs, whether a subclass overrides ToExpression or
    // implements the interface again.
    private static Type ExpressionDeclaringType<T>(ISpecification<T> specification)
    {
        Func<Expression<Func<T, bool>>> toExpression = specification.ToExpression;
        return toExpression.Method.DeclaringType!;
    }

    // An explicit implementation is named after its interface: "Masterly.Specification.ISpecification<...>.IsSatisfiedBy".
    private static bool DeclaresEvaluation<T>(Type type)
    {
        const string Name = nameof(ISpecification<>.IsSatisfiedBy);

        return type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Any(method => method.IsVirtual && (method.Name == Name || method.Name.EndsWith("." + Name, StringComparison.Ordinal))
                && method.GetParameters() is [{ } parameter] && parameter.ParameterType == typeof(T));
    }

    // The namespace tells the two apart when the library is compiled or merged into the user's assembly.
    private static bool IsLibraryType(Type type)
    {
        return type.Assembly == typeof(ISpecification<>).Assembly && type.Namespace == typeof(ISpecification<>).Namespace;
    }
}
