using Microsoft.Extensions.DependencyInjection;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// The repository that <c>AddContextFactoryRepositories</c> registers. Like <see cref="RegisteredRepository{T}"/>, it
/// learns the context from the registration, here through a <see cref="RegisteredContextFactory{TContext}"/>.
/// </summary>
internal sealed class RegisteredContextFactoryRepository<T>(IServiceProvider services, RepositoryRegistration registration)
    : ContextFactoryRepositoryBase<T, DbContext>(
        (IDbContextFactory<DbContext>)services.GetRequiredService(registration.ContextSource), registration.Evaluator)
    where T : class;
