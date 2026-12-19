using System.Reflection;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Entity Framework's query options for one entity type, as delegates.
/// </summary>
/// <remarks>
/// Those options are generic methods constrained to reference types, while an evaluation step is
/// generic over any type. The methods are therefore bound once per entity type through reflection
/// and called through delegates from then on.
/// </remarks>
internal static class EntityQueryOperations<T>
{
    public static Func<IQueryable<T>, IQueryable<T>> AsNoTracking =>
        field ??= Bind(typeof(EntityFrameworkQueryableExtensions), nameof(EntityFrameworkQueryableExtensions.AsNoTracking));

    public static Func<IQueryable<T>, IQueryable<T>> AsNoTrackingWithIdentityResolution =>
        field ??= Bind(typeof(EntityFrameworkQueryableExtensions), nameof(EntityFrameworkQueryableExtensions.AsNoTrackingWithIdentityResolution));

    public static Func<IQueryable<T>, IQueryable<T>> AsTracking =>
        field ??= Bind(typeof(EntityFrameworkQueryableExtensions), nameof(EntityFrameworkQueryableExtensions.AsTracking));

    public static Func<IQueryable<T>, IQueryable<T>> IgnoreQueryFilters =>
        field ??= Bind(typeof(EntityFrameworkQueryableExtensions), nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters));

    public static Func<IQueryable<T>, IQueryable<T>> IgnoreAutoIncludes =>
        field ??= Bind(typeof(EntityFrameworkQueryableExtensions), nameof(EntityFrameworkQueryableExtensions.IgnoreAutoIncludes));

    public static Func<IQueryable<T>, IQueryable<T>> AsSplitQuery =>
        field ??= Bind(typeof(RelationalQueryableExtensions), nameof(RelationalQueryableExtensions.AsSplitQuery));

    public static Func<IQueryable<T>, string, IQueryable<T>> IncludePath =>
        field ??= Find(
            typeof(EntityFrameworkQueryableExtensions),
            nameof(EntityFrameworkQueryableExtensions.Include),
            static method => method.GetParameters() is [_, { ParameterType: Type second }] && second == typeof(string))
            .CreateDelegate<Func<IQueryable<T>, string, IQueryable<T>>>();

    private static Func<IQueryable<T>, IQueryable<T>> Bind(Type owner, string name) =>
        Find(owner, name, static method => method.GetParameters().Length == 1)
            .CreateDelegate<Func<IQueryable<T>, IQueryable<T>>>();

    private static MethodInfo Find(Type owner, string name, Func<MethodInfo, bool> shape)
    {
        MethodInfo definition = owner
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(method => method.Name == name && method.GetGenericArguments().Length == 1 && shape(method));

        try
        {
            return definition.MakeGenericMethod(typeof(T));
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                $"{name} applies to entity types only, and {typeof(T).Name} is not a reference type.", exception);
        }
    }
}
