namespace Masterly.Specification.EntityFrameworkCore;

/// <summary>
/// Presents the factory of one context as a factory of <see cref="DbContext"/>, which is all that
/// <see cref="RegisteredContextFactoryRepository{T}"/> can name: the container gives it no context type.
/// </summary>
internal sealed class RegisteredContextFactory<TContext>(IDbContextFactory<TContext> factory) : IDbContextFactory<DbContext>
    where TContext : DbContext
{
    public DbContext CreateDbContext() => factory.CreateDbContext();

    public async Task<DbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
}
