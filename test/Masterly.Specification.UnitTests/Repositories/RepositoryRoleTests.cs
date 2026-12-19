using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// The repository contracts are sums of small roles, so a client can ask for, and a test can fake, only what it uses.
/// </summary>
public class RepositoryRoleTests
{
    private sealed record Customer(int Id, string Name, bool IsActive);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static InMemoryRepository<Customer> Create() =>
        new([new(1, "Alice", true), new(2, "Bob", false), new(3, "Carol", true)]);

    private static readonly ISpecification<Customer> Active = Spec.Where<Customer>(c => c.IsActive);

    private static readonly ISpecification<Customer> Bob = Spec.Where<Customer>(c => c.Name == "Bob");

    private static QuerySpecification<Customer> ByIdDescending() => Spec.Query<Customer>().OrderByDescending(c => c.Id);

    [Fact]
    public async Task A_Finder_Should_Find_One_Entity()
    {
        IEntityFinder<Customer> finder = Create();

        (await finder.GetByIdAsync(2, Ct)).ShouldNotBeNull().Name.ShouldBe("Bob");
        (await finder.FirstOrDefaultAsync(ByIdDescending(), Ct)).ShouldNotBeNull().Id.ShouldBe(3);
        (await finder.FirstOrDefaultAsync(ByIdDescending().Select(c => c.Name), Ct)).ShouldBe("Carol");
        (await finder.SingleOrDefaultAsync(ByIdDescending().Where(c => c.Id == 1), Ct)).ShouldNotBeNull().Name.ShouldBe("Alice");
        (await finder.SingleOrDefaultAsync(ByIdDescending().Where(c => c.Id == 1).Select(c => c.Name), Ct)).ShouldBe("Alice");
        (await finder.FirstOrDefaultAsync(Bob, Ct)).ShouldNotBeNull().Id.ShouldBe(2);
        (await finder.SingleOrDefaultAsync(Bob, Ct)).ShouldNotBeNull().Id.ShouldBe(2);
        await Should.ThrowAsync<InvalidOperationException>(() => finder.SingleOrDefaultAsync(Active, Ct));
    }

    [Fact]
    public async Task A_Lister_Should_List_Page_And_Stream()
    {
        IEntityLister<Customer> lister = Create();
        List<int> streamed = [];

        await foreach (Customer customer in lister.AsAsyncEnumerable(ByIdDescending()))
            streamed.Add(customer.Id);

        streamed.ShouldBe([3, 2, 1]);
        (await lister.ListAsync(Ct)).Count.ShouldBe(3);
        (await lister.ListAsync(ByIdDescending(), Ct)).Select(c => c.Id).ShouldBe([3, 2, 1]);
        (await lister.ListAsync(ByIdDescending().Select(c => c.Name), Ct)).ShouldBe(["Carol", "Bob", "Alice"]);
        (await lister.ListAsync(Active, Ct)).Select(c => c.Id).ShouldBe([1, 3]);
        (await lister.PageAsync(ByIdDescending().Page(1, 2), Ct)).TotalCount.ShouldBe(3);
        (await lister.PageAsync(ByIdDescending().Page(2, 2).Select(c => c.Name), Ct)).Items.ShouldBe(["Alice"]);
    }

    [Fact]
    public async Task A_Counter_Should_Count()
    {
        IEntityCounter<Customer> counter = Create();

        (await counter.CountAsync(Ct)).ShouldBe(3);
        (await counter.CountAsync(Spec.Query<Customer>().Where(Active), Ct)).ShouldBe(2);
        (await counter.CountAsync(Active, Ct)).ShouldBe(2);
        (await counter.AnyAsync(Ct)).ShouldBeTrue();
        (await counter.AnyAsync(Spec.Query<Customer>().Where(c => c.Id > 3), Ct)).ShouldBeFalse();
        (await counter.AnyAsync(Bob, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_Write_Repository_Should_Change_Entities()
    {
        InMemoryRepository<Customer> store = Create();
        IWriteRepository<Customer> writer = store;
        Customer dave = await writer.AddAsync(new(4, "Dave", false), Ct);

        (await writer.AddRangeAsync([new(5, "Eve", true), new(6, "Finn", true)], Ct)).Count.ShouldBe(2);
        (await writer.UpdateAsync(dave, Ct)).ShouldBe(1);
        (await writer.UpdateRangeAsync([dave], Ct)).ShouldBe(1);
        (await writer.DeleteAsync(dave, Ct)).ShouldBe(1);
        (await writer.DeleteRangeAsync(Bob, Ct)).ShouldBe(1);
        (await writer.DeleteRangeAsync(Spec.Query<Customer>().Where(c => c.Id == 6), Ct)).ShouldBe(1);
        await writer.SaveChangesAsync(Ct);

        (await store.ListAsync(Ct)).Select(c => c.Id).ShouldBe([1, 3, 5]);
    }

    // Implements the one role its client needs; a fake of IReadRepository<T> has fifteen members.
    private sealed class FixedCount(int count) : IEntityCounter<Customer>
    {
        public Task<int> CountAsync(CancellationToken cancellationToken = default) => Task.FromResult(count);

        public Task<int> CountAsync(QuerySpecification<Customer> specification, CancellationToken cancellationToken = default) => Task.FromResult(count);

        public Task<bool> AnyAsync(CancellationToken cancellationToken = default) => Task.FromResult(count > 0);

        public Task<bool> AnyAsync(QuerySpecification<Customer> specification, CancellationToken cancellationToken = default) => Task.FromResult(count > 0);
    }

    [Fact]
    public async Task A_Plain_Specification_Should_Work_With_A_Role_Someone_Else_Implements()
    {
        IEntityCounter<Customer> counter = new FixedCount(7);

        (await counter.CountAsync(Active, Ct)).ShouldBe(7);
        (await counter.AnyAsync(Active, Ct)).ShouldBeTrue();
    }

    [Fact]
    public void The_Read_Contracts_Should_Offer_No_Way_To_Write()
    {
        Type[] read = [typeof(IReadRepository<>), .. typeof(IReadRepository<>).GetInterfaces()];
        string[] write = [.. typeof(IWriteRepository<>).GetMethods().Select(m => m.Name)];

        read.Length.ShouldBe(4);
        read.SelectMany(t => t.GetMethods()).Select(m => m.Name).Intersect(write).ShouldBeEmpty();
        typeof(IWriteRepository<>).GetInterfaces().ShouldBeEmpty();
        typeof(IRepository<>).GetMethods().ShouldBeEmpty();
    }

    [Fact]
    public void The_Core_Package_Should_Not_Depend_On_A_Data_Store()
    {
        typeof(ISpecification<>).Assembly.GetReferencedAssemblies().Select(a => a.Name!)
            .ShouldNotContain(name => name.StartsWith("Microsoft.EntityFrameworkCore") || name.StartsWith("System.Data"));
    }
}
