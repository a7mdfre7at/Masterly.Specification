using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Registers repositories in a service collection.
/// </summary>
public static class RepositoryServiceCollectionExtensions
{
    private static readonly Type[] RepositoryInterfaces =
    [
        typeof(IRepository<>),
        typeof(IReadRepository<>),
        typeof(IWriteRepository<>),
        typeof(IEntityFinder<>),
        typeof(IEntityLister<>),
        typeof(IEntityCounter<>)
    ];

    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers a scoped repository over <typeparamref name="TContext"/> for every entity type, behind
        /// <see cref="IRepository{T}"/>, <see cref="IReadRepository{T}"/> and the interfaces those are made of.
        /// Register the context itself as usual, for example with <c>AddDbContext</c>.
        /// </summary>
        /// <remarks>
        /// An interface that is already registered for every entity type keeps its registration, and a repository
        /// registered for one entity type is used for that type, whether it is registered before or after this call.
        /// Register such a repository for each interface your code asks for: the others still resolve to the general one.
        /// </remarks>
        /// <param name="evaluator">The evaluator to use; <see cref="SpecificationEvaluator.Default"/> when omitted.</param>
        /// <typeparam name="TContext">The type of the context.</typeparam>
        /// <returns>The same service collection.</returns>
        /// <exception cref="InvalidOperationException">
        /// Repositories were already added for another context, with another evaluator, or with
        /// <c>AddContextFactoryRepositories</c>.
        /// </exception>
        public IServiceCollection AddRepositories<TContext>(QueryEvaluator? evaluator = null)
            where TContext : DbContext =>
            Add<TContext>(services, typeof(TContext), evaluator, typeof(RegisteredRepository<>), ServiceLifetime.Scoped);

        /// <summary>
        /// Registers a repository for every entity type that creates a fresh <typeparamref name="TContext"/> for each
        /// operation, behind the same interfaces as <c>AddRepositories</c>. Use it where a context cannot be shared for
        /// the lifetime of a scope, such as Blazor Server components and background services. Register the factory
        /// itself with <c>AddDbContextFactory</c> or <c>AddPooledDbContextFactory</c>.
        /// </summary>
        /// <remarks>
        /// The repositories hold no context and are transient, so a singleton such as a hosted service can take one
        /// as long as the factory is a singleton, which is its default. Entities are returned detached, as described at
        /// <see cref="ContextFactoryRepositoryBase{T, TContext}"/>. Registrations of your own are treated as by
        /// <c>AddRepositories</c>.
        /// </remarks>
        /// <param name="evaluator">The evaluator to use; <see cref="SpecificationEvaluator.Default"/> when omitted.</param>
        /// <typeparam name="TContext">The type of the context.</typeparam>
        /// <returns>The same service collection.</returns>
        /// <exception cref="InvalidOperationException">
        /// Repositories were already added for another context, with another evaluator, or with <c>AddRepositories</c>.
        /// </exception>
        public IServiceCollection AddContextFactoryRepositories<TContext>(QueryEvaluator? evaluator = null)
            where TContext : DbContext
        {
            Add<TContext>(
                services, typeof(RegisteredContextFactory<TContext>), evaluator, typeof(RegisteredContextFactoryRepository<>), ServiceLifetime.Transient);

            services.TryAddTransient<RegisteredContextFactory<TContext>>();

            return services;
        }
    }

    private static IServiceCollection Add<TContext>(
        IServiceCollection services, Type contextSource, QueryEvaluator? evaluator, Type repositoryType, ServiceLifetime lifetime)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(services);

        RepositoryRegistration registration = new(typeof(TContext), contextSource, evaluator ?? SpecificationEvaluator.Default);

        RepositoryRegistration? existing = services
            .Where(service => service.ServiceType == typeof(RepositoryRegistration))
            .Select(service => (RepositoryRegistration?)service.ImplementationInstance)
            .FirstOrDefault();

        if (existing is not null && existing != registration)
        {
            throw new InvalidOperationException(
                $"Repositories for {existing.ContextType.Name} are already registered, so others cannot be added for " +
                $"{typeof(TContext).Name}: IRepository<T> can only resolve to one of them. Call either AddRepositories or " +
                "AddContextFactoryRepositories, with one context and one evaluator. For a second context, derive a class from " +
                "RepositoryBase<T> or ContextFactoryRepositoryBase<T, TContext> and register it for each entity type.");
        }

        services.TryAddSingleton(registration);

        foreach (Type repositoryInterface in RepositoryInterfaces)
            services.TryAdd(new ServiceDescriptor(repositoryInterface, repositoryType, lifetime));

        return services;
    }
}
