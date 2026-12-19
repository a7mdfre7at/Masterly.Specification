using Microsoft.Extensions.DependencyInjection;

namespace Masterly.Specification.EntityFrameworkCore.UnitTests;

public sealed class RepositoryRegistrationTests : IDisposable
{
    private readonly TestDatabase _database = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private sealed class OtherContext(DbContextOptions<OtherContext> options) : DbContext(options);

    private sealed class GoldCustomerRepository(ShopContext context) : RepositoryBase<Customer>(context)
    {
        protected override IQueryable<Customer> Source => base.Source.Where(c => c.Tier == Tier.Gold);
    }

    private sealed class OwnRepository<T>(ShopContext context) : RepositoryBase<T>(context)
        where T : class;

    private sealed class FirstOnlyStep : IQueryEvaluationStep
    {
        public QueryEvaluationPhase Phase => QueryEvaluationPhase.Paging;

        public IQueryable<T> Apply<T>(IQueryable<T> source, QuerySpecification<T> specification) => source.Take(1);
    }

    private sealed class ContextFactory(TestDatabase database) : IDbContextFactory<ShopContext>
    {
        public int Created { get; private set; }

        public ShopContext CreateDbContext()
        {
            Created++;
            return database.CreateContext();
        }
    }

    // Stands for a hosted service: a singleton that takes a repository.
    private sealed class Worker(IRepository<Customer> customers)
    {
        public Task<int> CountAsync() => customers.CountAsync(Ct);
    }

    private ServiceCollection FactoryServices(ContextFactory? factory = null)
    {
        ServiceCollection services = new();
        services.AddSingleton<IDbContextFactory<ShopContext>>(factory ?? new ContextFactory(_database));
        return services;
    }

    private ServiceCollection Services()
    {
        ServiceCollection services = new();
        services.AddScoped(_ => _database.CreateContext());
        return services;
    }

    private static ServiceProvider Build(IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private static QuerySpecification<Customer> ByName() => Spec.Query<Customer>().OrderBy(c => c.Name);

    [Fact]
    public async Task AddRepositories_Should_Register_A_Working_Repository_For_Every_Entity_Type()
    {
        await using ServiceProvider provider = Build(Services().AddRepositories<ShopContext>());
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        IReadRepository<Customer> customers = scope.ServiceProvider.GetRequiredService<IReadRepository<Customer>>();
        IRepository<Order> orders = scope.ServiceProvider.GetRequiredService<IRepository<Order>>();

        (await customers.ListAsync(ByName(), Ct)).Select(c => c.Name).ShouldBe(["100% Dave", "Alice", "Bob", "Carol", "Eve"]);
        (await orders.CountAsync(Ct)).ShouldBe(4);
    }

    [Theory]
    [InlineData(typeof(IRepository<Customer>))]
    [InlineData(typeof(IReadRepository<Customer>))]
    [InlineData(typeof(IWriteRepository<Customer>))]
    [InlineData(typeof(IEntityFinder<Customer>))]
    [InlineData(typeof(IEntityLister<Customer>))]
    [InlineData(typeof(IEntityCounter<Customer>))]
    public void AddRepositories_Should_Register_Each_Interface(Type repositoryInterface)
    {
        using ServiceProvider provider = Build(Services().AddRepositories<ShopContext>());
        using IServiceScope scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService(repositoryInterface).ShouldBeAssignableTo<RepositoryBase<Customer>>();
    }

    [Fact]
    public async Task AddRepositories_Should_Use_The_Context_Of_The_Scope()
    {
        await using ServiceProvider provider = Build(Services().AddRepositories<ShopContext>());
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        await using AsyncServiceScope otherScope = provider.CreateAsyncScope();

        Customer? alice = await scope.ServiceProvider.GetRequiredService<IRepository<Customer>>().GetByIdAsync(1, Ct);

        scope.ServiceProvider.GetRequiredService<ShopContext>().Entry(alice.ShouldNotBeNull()).State.ShouldBe(EntityState.Unchanged);
        otherScope.ServiceProvider.GetRequiredService<ShopContext>().Entry(alice).State.ShouldBe(EntityState.Detached);
    }

    [Fact]
    public async Task AddRepositories_Should_Use_The_Given_Evaluator()
    {
        QueryEvaluator evaluator = SpecificationEvaluator.Default.With(new FirstOnlyStep());

        await using ServiceProvider provider = Build(Services().AddRepositories<ShopContext>(evaluator));
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<IRepository<Customer>>().ListAsync(ByName(), Ct))
            .ShouldHaveSingleItem().Name.ShouldBe("100% Dave");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AddRepositories_Should_Leave_A_Repository_For_One_Entity_Type_In_Use(bool registeredFirst)
    {
        ServiceCollection services = Services();

        if (registeredFirst)
            services.AddScoped<IReadRepository<Customer>, GoldCustomerRepository>();

        services.AddRepositories<ShopContext>();

        if (!registeredFirst)
            services.AddScoped<IReadRepository<Customer>, GoldCustomerRepository>();

        await using ServiceProvider provider = Build(services);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<IReadRepository<Customer>>().CountAsync(Ct)).ShouldBe(3);

        // Only the interface it was registered for is replaced.
        (await scope.ServiceProvider.GetRequiredService<IRepository<Customer>>().CountAsync(Ct)).ShouldBe(5);
    }

    [Fact]
    public void AddRepositories_Should_Keep_An_Earlier_Registration_For_Every_Entity_Type()
    {
        ServiceCollection services = Services();
        services.AddScoped(typeof(IRepository<>), typeof(OwnRepository<>));
        services.AddRepositories<ShopContext>();

        using ServiceProvider provider = Build(services);
        using IServiceScope scope = provider.CreateScope();

        scope.ServiceProvider.GetRequiredService<IRepository<Order>>().ShouldBeOfType<OwnRepository<Order>>();
        scope.ServiceProvider.GetRequiredService<IReadRepository<Order>>().ShouldNotBeOfType<OwnRepository<Order>>();
    }

    [Fact]
    public void AddRepositories_Should_Do_Nothing_When_Repeated()
    {
        ServiceCollection services = Services();
        services.AddRepositories<ShopContext>().ShouldBeSameAs(services);
        int registered = services.Count;

        services.AddRepositories<ShopContext>();
        services.AddRepositories<ShopContext>(SpecificationEvaluator.Default);

        services.Count.ShouldBe(registered);
    }

    [Fact]
    public void AddRepositories_Should_Refuse_A_Second_Context_Or_Evaluator()
    {
        IServiceCollection services = Services().AddRepositories<ShopContext>();
        int registered = services.Count;

        InvalidOperationException exception = Should.Throw<InvalidOperationException>(() => services.AddRepositories<OtherContext>());
        exception.Message.ShouldContain(nameof(ShopContext));
        exception.Message.ShouldContain(nameof(OtherContext));

        Should.Throw<InvalidOperationException>(() => services.AddRepositories<ShopContext>(QueryEvaluator.Default));
        services.Count.ShouldBe(registered);
    }

    [Theory]
    [InlineData(typeof(IRepository<Customer>))]
    [InlineData(typeof(IReadRepository<Customer>))]
    [InlineData(typeof(IWriteRepository<Customer>))]
    [InlineData(typeof(IEntityFinder<Customer>))]
    [InlineData(typeof(IEntityLister<Customer>))]
    [InlineData(typeof(IEntityCounter<Customer>))]
    public void AddContextFactoryRepositories_Should_Register_Each_Interface(Type repositoryInterface)
    {
        using ServiceProvider provider = Build(FactoryServices().AddContextFactoryRepositories<ShopContext>());

        provider.GetRequiredService(repositoryInterface).ShouldBeAssignableTo<ContextFactoryRepositoryBase<Customer, DbContext>>();
    }

    [Fact]
    public async Task AddContextFactoryRepositories_Should_Create_A_Context_For_Each_Operation()
    {
        ContextFactory factory = new(_database);

        await using ServiceProvider provider = Build(FactoryServices(factory).AddContextFactoryRepositories<ShopContext>());
        IRepository<Customer> customers = provider.GetRequiredService<IRepository<Customer>>();
        factory.Created.ShouldBe(0);

        Customer bob = (await customers.GetByIdAsync(2, Ct)).ShouldNotBeNull();
        bob.Name = "Robert";
        (await customers.UpdateAsync(bob, Ct)).ShouldBe(1);

        (await customers.ListAsync(ByName(), Ct)).Select(c => c.Name).ShouldBe(["100% Dave", "Alice", "Carol", "Eve", "Robert"]);
        factory.Created.ShouldBe(3);
    }

    [Fact]
    public void AddContextFactoryRepositories_Should_Fail_Validation_Without_A_Factory()
    {
        IServiceCollection services = new ServiceCollection().AddContextFactoryRepositories<ShopContext>();

        Should.Throw<AggregateException>(() => Build(services)).Message.ShouldContain("IDbContextFactory");
    }

    [Fact]
    public async Task AddContextFactoryRepositories_Should_Serve_A_Singleton()
    {
        IServiceCollection services = FactoryServices().AddContextFactoryRepositories<ShopContext>().AddSingleton<Worker>();

        await using ServiceProvider provider = Build(services);

        (await provider.GetRequiredService<Worker>().CountAsync()).ShouldBe(5);
    }

    [Theory]
    [InlineData(ServiceLifetime.Singleton)]
    [InlineData(ServiceLifetime.Scoped)]
    public async Task AddContextFactoryRepositories_Should_Work_With_The_Factory_Of_Entity_Framework(ServiceLifetime lifetime)
    {
        using ShopContext shop = _database.CreateContext();
        ServiceCollection services = new();
        services.AddDbContextFactory<ShopContext>(options => options.UseSqlite(shop.Database.GetDbConnection()), lifetime);
        services.AddContextFactoryRepositories<ShopContext>();

        await using ServiceProvider provider = Build(services);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        (await scope.ServiceProvider.GetRequiredService<IReadRepository<Order>>().CountAsync(Ct)).ShouldBe(4);
    }

    [Fact]
    public async Task AddContextFactoryRepositories_Should_Use_The_Given_Evaluator()
    {
        QueryEvaluator evaluator = SpecificationEvaluator.Default.With(new FirstOnlyStep());

        await using ServiceProvider provider = Build(FactoryServices().AddContextFactoryRepositories<ShopContext>(evaluator));

        (await provider.GetRequiredService<IRepository<Customer>>().ListAsync(ByName(), Ct))
            .ShouldHaveSingleItem().Name.ShouldBe("100% Dave");
    }

    [Fact]
    public void AddContextFactoryRepositories_Should_Do_Nothing_When_Repeated()
    {
        ServiceCollection services = FactoryServices();
        services.AddContextFactoryRepositories<ShopContext>().ShouldBeSameAs(services);
        int registered = services.Count;

        services.AddContextFactoryRepositories<ShopContext>();

        services.Count.ShouldBe(registered);
    }

    [Fact]
    public void The_Two_Kinds_Of_Repositories_Should_Not_Be_Added_Together()
    {
        IServiceCollection shared = Services().AddRepositories<ShopContext>();
        IServiceCollection perOperation = FactoryServices().AddContextFactoryRepositories<ShopContext>();

        Should.Throw<InvalidOperationException>(() => shared.AddContextFactoryRepositories<ShopContext>());
        Should.Throw<InvalidOperationException>(() => perOperation.AddRepositories<ShopContext>());
    }

    [Fact]
    public void AddContextFactoryRepositories_Should_Reject_A_Null_Service_Collection() =>
        Should.Throw<ArgumentNullException>(() => ((IServiceCollection)null!).AddContextFactoryRepositories<ShopContext>());

    [Fact]
    public void AddRepositories_Should_Reject_A_Null_Service_Collection() =>
        Should.Throw<ArgumentNullException>(() => ((IServiceCollection)null!).AddRepositories<ShopContext>());
}
