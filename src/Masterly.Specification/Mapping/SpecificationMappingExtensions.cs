using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Extension methods that re-target a specification written for one type so it applies to another:
/// a parent object, a collection on a parent, a derived type or a base type. The results are plain
/// expressions with no invocations, so query providers can translate them.
/// </summary>
public static class SpecificationMappingExtensions
{
    private static readonly MethodInfo AnyMethod = FindEnumerableMethod(nameof(Enumerable.Any));
    private static readonly MethodInfo AllMethod = FindEnumerableMethod(nameof(Enumerable.All));

    /// <summary>
    /// Applies a specification for <typeparamref name="T"/> to the <typeparamref name="T"/> reached from a
    /// parent object: <c>inAmman.On((Customer c) => c.Address)</c>.
    /// </summary>
    public static ISpecification<TParent> On<TParent, T>(
        this ISpecification<T> specification,
        Expression<Func<TParent, T>> selector)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(selector);

        return new RebuiltSpecification<TParent>(() =>
        {
            Expression<Func<T, bool>> expression = specification.ToExpression();
            Expression<Func<TParent, T>> parent = OwnParameter(selector, expression.Body);
            Expression body = ExpressionParameterReplacer.Replace(expression.Body, expression.Parameters[0], parent.Body);

            return Expression.Lambda<Func<TParent, bool>>(body, parent.Parameters);
        });
    }

    /// <summary>
    /// Requires at least one element of a collection on the parent to satisfy the specification:
    /// <c>highValue.ForAny((Customer c) => c.Orders)</c>.
    /// </summary>
    public static ISpecification<TParent> ForAny<TParent, T>(
        this ISpecification<T> specification,
        Expression<Func<TParent, IEnumerable<T>>> collection)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(collection);

        return Quantify(specification, collection, AnyMethod, false);
    }

    /// <summary>
    /// Requires every element of a collection on the parent to satisfy the specification.
    /// An empty collection satisfies it.
    /// </summary>
    public static ISpecification<TParent> ForAll<TParent, T>(
        this ISpecification<T> specification,
        Expression<Func<TParent, IEnumerable<T>>> collection)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(collection);

        return Quantify(specification, collection, AllMethod, false);
    }

    /// <summary>
    /// Requires that no element of a collection on the parent satisfies the specification.
    /// </summary>
    public static ISpecification<TParent> ForNone<TParent, T>(
        this ISpecification<T> specification,
        Expression<Func<TParent, IEnumerable<T>>> collection)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(collection);

        return Quantify(specification, collection, AnyMethod, true);
    }

    /// <summary>
    /// Re-types a specification written for a base type so it can be combined with specifications for a
    /// derived type: <c>isAlive.Narrow&lt;Animal, Dog&gt;()</c>.
    /// </summary>
    public static ISpecification<TDerived> Narrow<TBase, TDerived>(this ISpecification<TBase> specification)
        where TDerived : TBase
    {
        ArgumentNullException.ThrowIfNull(specification);

        return new RebuiltSpecification<TDerived>(() =>
        {
            Expression<Func<TBase, bool>> expression = specification.ToExpression();
            ParameterExpression parameter = Expression.Parameter(typeof(TDerived), expression.Parameters[0].Name);
            Expression body = ExpressionParameterReplacer.Replace(
                expression.Body, expression.Parameters[0], Expression.Convert(parameter, typeof(TBase)));

            return Expression.Lambda<Func<TDerived, bool>>(body, parameter);
        });
    }

    /// <summary>
    /// Lifts a specification written for a derived type to its base type. The result is satisfied only
    /// by objects that are a <typeparamref name="TDerived"/> and satisfy the specification:
    /// <c>isPuppy.Widen&lt;Dog, Animal&gt;()</c>.
    /// </summary>
    public static ISpecification<TBase> Widen<TDerived, TBase>(this ISpecification<TDerived> specification)
        where TDerived : TBase
    {
        ArgumentNullException.ThrowIfNull(specification);

        return new RebuiltSpecification<TBase>(() =>
        {
            Expression<Func<TDerived, bool>> expression = specification.ToExpression();
            ParameterExpression parameter = Expression.Parameter(typeof(TBase), expression.Parameters[0].Name);
            Expression body = Expression.AndAlso(
                Expression.TypeIs(parameter, typeof(TDerived)),
                ExpressionParameterReplacer.Replace(
                    expression.Body, expression.Parameters[0], Expression.Convert(parameter, typeof(TDerived))));

            return Expression.Lambda<Func<TBase, bool>>(body, parameter);
        });
    }

    private static ISpecification<TParent> Quantify<TParent, T>(
        ISpecification<T> specification,
        Expression<Func<TParent, IEnumerable<T>>> collection,
        MethodInfo quantifier,
        bool negate)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(collection);

        return new RebuiltSpecification<TParent>(() =>
        {
            // The embedded lambda gets a parameter of its own, so it never redeclares one of an enclosing lambda.
            Expression<Func<T, bool>> expression = specification.ToExpression();
            ParameterExpression element = Expression.Parameter(typeof(T), expression.Parameters[0].Name);
            Expression predicate = Expression.Lambda<Func<T, bool>>(
                ExpressionParameterReplacer.Replace(expression.Body, expression.Parameters[0], element), element);
            Expression<Func<TParent, IEnumerable<T>>> parent = OwnParameter(collection, predicate);
            Expression body = Expression.Call(
                quantifier.MakeGenericMethod(typeof(T)), parent.Body, predicate);

            if (negate)
                body = Expression.Not(body);

            return Expression.Lambda<Func<TParent, bool>>(body, parent.Parameters);
        });
    }

    // The selector with a parameter of its own when the embedded expression declares the selector's (both built from
    // one lambda), so no lambda in it redeclares the parameter of the lambda it is nested in.
    private static Expression<Func<TParent, TResult>> OwnParameter<TParent, TResult>(
        Expression<Func<TParent, TResult>> selector, Expression embedded)
    {
        if (!ExpressionFuncExtender.DeclaresAny(embedded, selector.Parameters, readValues: true))
            return selector;

        ParameterExpression parameter = Expression.Parameter(typeof(TParent), selector.Parameters[0].Name);
        return Expression.Lambda<Func<TParent, TResult>>(
            ExpressionParameterReplacer.Replace(selector.Body, selector.Parameters[0], parameter), parameter);
    }

    private static MethodInfo FindEnumerableMethod(string name)
    {
        return typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == name && m.GetParameters().Length == 2);
    }
}
