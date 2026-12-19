using System.Collections.Concurrent;
using System.Reflection;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Applies the includes of a query specification with <c>Include</c> and <c>ThenInclude</c>.
/// </summary>
public sealed class IncludeStep : IQueryEvaluationStep
{
    private static readonly MethodInfo IncludeDefinition = typeof(EntityFrameworkQueryableExtensions)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(static method => method.Name == nameof(EntityFrameworkQueryableExtensions.Include)
            && method.GetGenericArguments().Length == 2);

    // ThenInclude has one overload that continues from a collection navigation and one that
    // continues from a reference; they differ in whether the previous property is IEnumerable<>.
    private static readonly MethodInfo ThenIncludeAfterCollection = ThenIncludeDefinition(afterCollection: true);
    private static readonly MethodInfo ThenIncludeAfterReference = ThenIncludeDefinition(afterCollection: false);

    private static readonly ConcurrentDictionary<(MethodInfo Definition, Type Entity, Type Previous, Type Property), MethodInfo> Bound = new();

    private IncludeStep()
    {
    }

    /// <summary>
    /// Gets the shared instance.
    /// </summary>
    public static IncludeStep Instance { get; } = new();

    /// <inheritdoc />
    public QueryEvaluationPhase Phase => QueryEvaluationPhase.Shaping;

    /// <inheritdoc />
    public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification)
    {
        foreach (IncludeDescriptor include in specification.Includes)
        {
            source = include switch
            {
                StringInclude path => EntityQueryOperations<T>.IncludePath(source, path.Path),
                ExpressionInclude navigation => Include(source, navigation)
            };
        }

        return source;
    }

    private static IQueryable<T> Include<T>(IQueryable<T> source, ExpressionInclude include)
    {
        LambdaExpression first = include.Steps[0];
        object query = Bind(IncludeDefinition, typeof(T), typeof(T), first.ReturnType).Invoke(null, [source, first])!;
        Type previous = first.ReturnType;

        foreach (LambdaExpression step in include.Steps.Skip(1))
        {
            Type element = step.Parameters[0].Type;

            // A reference navigation is the element itself (or derives from it); anything else
            // that reached here is a collection of the element.
            MethodInfo definition = element.IsAssignableFrom(previous) ? ThenIncludeAfterReference : ThenIncludeAfterCollection;

            query = Bind(definition, typeof(T), element, step.ReturnType).Invoke(null, [query, step])!;
            previous = step.ReturnType;
        }

        return (IQueryable<T>)query;
    }

    private static MethodInfo Bind(MethodInfo definition, Type entity, Type previous, Type property) =>
        Bound.GetOrAdd((definition, entity, previous, property), static key =>
        {
            try
            {
                return key.Definition.GetGenericArguments().Length == 2
                    ? key.Definition.MakeGenericMethod(key.Entity, key.Property)
                    : key.Definition.MakeGenericMethod(key.Entity, key.Previous, key.Property);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException(
                    $"Include applies to entity types only, and {key.Entity.Name} is not a reference type.", exception);
            }
        });

    private static MethodInfo ThenIncludeDefinition(bool afterCollection) => typeof(EntityFrameworkQueryableExtensions)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method => method.Name == nameof(EntityFrameworkQueryableExtensions.ThenInclude)
            && method.GetGenericArguments().Length == 3
            && method.GetParameters()[0].ParameterType.GetGenericArguments()[1].IsGenericType == afterCollection);
}
