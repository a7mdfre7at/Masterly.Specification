using Microsoft.Extensions.DependencyInjection;

namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// The repository that <c>AddRepositories</c> registers. A container can only map <c>IRepository&lt;&gt;</c> to a class
/// with the same single type parameter, so the context type comes from the registration and not from a second one.
/// </summary>
internal sealed class RegisteredRepository<T>(IServiceProvider services, RepositoryRegistration registration)
    : RepositoryBase<T>((DbContext)services.GetRequiredService(registration.ContextSource), registration.Evaluator)
    where T : class;
