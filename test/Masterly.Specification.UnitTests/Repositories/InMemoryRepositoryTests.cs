using Shouldly;

namespace Masterly.Specification.UnitTests;

public class InMemoryRepositoryTests
{
    private sealed class Customer
    {
        public int Id { get; init; }
        public required string Name { get; init; }
        public int Age { get; set; }
        public bool IsActive { get; set; }
    }

    private sealed class Note
    {
        public required string Code { get; init; }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static InMemoryRepository<Customer> CreateRepository() => new(
    [
        new() { Id = 1, Name = "Alice", Age = 34, IsActive = true },
        new() { Id = 2, Name = "Bob", Age = 17, IsActive = true },
        new() { Id = 3, Name = "Carol", Age = 52, IsActive = false },
        new() { Id = 4, Name = "Dave", Age = 41, IsActive = true }
    ]);

    private static QuerySpecification<Customer> ActiveByName() =>
        Spec.Query<Customer>().Where(c => c.IsActive).OrderBy(c => c.Name);

    [Fact]
    public async Task Reads_Should_Evaluate_The_Query_Specification()
    {
        InMemoryRepository<Customer> repository = CreateRepository();

        (await repository.ListAsync(Ct)).Count.ShouldBe(4);
        (await repository.ListAsync(ActiveByName().Take(2), Ct)).Select(c => c.Name).ShouldBe(["Alice", "Bob"]);
        (await repository.ListAsync(ActiveByName().Select(c => c.Age), Ct)).ShouldBe([34, 17, 41]);
        (await repository.FirstOrDefaultAsync(ActiveByName(), Ct)).ShouldNotBeNull().Name.ShouldBe("Alice");
        (await repository.FirstOrDefaultAsync(ActiveByName().Select(c => c.Name), Ct)).ShouldBe("Alice");
        (await repository.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Id == 3), Ct)).ShouldNotBeNull();
        (await repository.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Id == 3).Select(c => c.Name), Ct)).ShouldBe("Carol");
        (await repository.SingleOrDefaultAsync(Spec.Query<Customer>().Where(c => c.Id == 30), Ct)).ShouldBeNull();
        await Should.ThrowAsync<InvalidOperationException>(() => repository.SingleOrDefaultAsync(ActiveByName(), Ct));
    }

    [Fact]
    public async Task Counts_Should_Ignore_Paging()
    {
        InMemoryRepository<Customer> repository = CreateRepository();

        (await repository.CountAsync(Ct)).ShouldBe(4);
        (await repository.CountAsync(ActiveByName().Page(2, 1), Ct)).ShouldBe(3);
        (await repository.AnyAsync(Ct)).ShouldBeTrue();
        (await repository.AnyAsync(ActiveByName().Skip(10), Ct)).ShouldBeTrue();
        (await new InMemoryRepository<Customer>().AnyAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task PageAsync_Should_Return_The_Page_And_The_Total()
    {
        InMemoryRepository<Customer> repository = CreateRepository();

        PagedResult<Customer> page = await repository.PageAsync(ActiveByName().Page(2, 2), Ct);
        PagedResult<string> names = await repository.PageAsync(ActiveByName().Page(1, 2).Select(c => c.Name), Ct);

        page.Items.Select(c => c.Name).ShouldBe(["Dave"]);
        page.TotalCount.ShouldBe(3);
        names.Items.ShouldBe(["Alice", "Bob"]);
        names.TotalCount.ShouldBe(3);
    }

    [Fact]
    public async Task A_Plain_Specification_Should_Be_Accepted_Directly()
    {
        IRepository<Customer> repository = CreateRepository();
        ISpecification<Customer> adult = Spec.Where<Customer>(c => c.Age >= 18);

        (await repository.ListAsync(adult, Ct)).Count.ShouldBe(3);
        (await repository.CountAsync(adult, Ct)).ShouldBe(3);
        (await repository.AnyAsync(adult.Not(), Ct)).ShouldBeTrue();
        (await repository.FirstOrDefaultAsync(adult, Ct)).ShouldNotBeNull().Name.ShouldBe("Alice");
        (await repository.SingleOrDefaultAsync(adult.Not(), Ct)).ShouldNotBeNull().Name.ShouldBe("Bob");
        (await repository.DeleteRangeAsync(adult.Not(), Ct)).ShouldBe(1);
        (await repository.CountAsync(Ct)).ShouldBe(3);
    }

    [Fact]
    public async Task GetByIdAsync_Should_Use_The_Id_Property_Or_A_Key_Selector()
    {
        InMemoryRepository<Customer> customers = CreateRepository();
        InMemoryRepository<Note> byCode = new([new() { Code = "A1" }], note => note.Code);
        InMemoryRepository<Note> withoutKey = new([new() { Code = "A1" }]);

        (await customers.GetByIdAsync(2, Ct)).ShouldNotBeNull().Name.ShouldBe("Bob");
        (await customers.GetByIdAsync(20, Ct)).ShouldBeNull();
        (await byCode.GetByIdAsync("A1", Ct)).ShouldNotBeNull();
        (await Should.ThrowAsync<InvalidOperationException>(() => withoutKey.GetByIdAsync("A1", Ct))).Message.ShouldContain("key selector");
    }

    [Fact]
    public async Task Writes_Should_Change_The_Store()
    {
        InMemoryRepository<Customer> repository = CreateRepository();
        Customer eve = new() { Id = 5, Name = "Eve", Age = 29, IsActive = true };

        (await repository.AddAsync(eve, Ct)).ShouldBeSameAs(eve);
        (await repository.AddRangeAsync([new() { Id = 6, Name = "Finn" }, new() { Id = 7, Name = "Gail" }], Ct)).Count.ShouldBe(2);
        (await repository.UpdateAsync(eve, Ct)).ShouldBe(1);
        (await repository.UpdateAsync(new() { Id = 99, Name = "Ghost" }, Ct)).ShouldBe(0);
        (await repository.UpdateRangeAsync([eve], Ct)).ShouldBe(1);
        (await repository.CountAsync(Ct)).ShouldBe(7);

        (await repository.DeleteAsync(eve, Ct)).ShouldBe(1);
        (await repository.DeleteAsync(eve, Ct)).ShouldBe(0);
        (await repository.DeleteRangeAsync(await repository.ListAsync(Spec.Query<Customer>().Where(c => c.Id > 5), Ct), Ct)).ShouldBe(2);
        (await repository.DeleteRangeAsync(Spec.Query<Customer>().Where(c => !c.IsActive).Take(0), Ct)).ShouldBe(1);
        (await repository.CountAsync(Ct)).ShouldBe(3);
        (await repository.SaveChangesAsync(Ct)).ShouldBe(0);
    }

    [Fact]
    public async Task AsAsyncEnumerable_Should_Stream_A_Snapshot()
    {
        InMemoryRepository<Customer> repository = CreateRepository();
        List<string> names = [];

        await foreach (Customer customer in repository.AsAsyncEnumerable(ActiveByName()).WithCancellation(Ct))
        {
            names.Add(customer.Name);

            // Changing the store while streaming does not disturb the enumeration.
            await repository.DeleteAsync(customer, Ct);
        }

        names.ShouldBe(["Alice", "Bob", "Dave"]);
        (await repository.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Operations_Should_Honour_Cancellation_And_Reject_Null()
    {
        InMemoryRepository<Customer> repository = CreateRepository();
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => repository.ListAsync(cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => repository.ListAsync(ActiveByName(), cancelled.Token));
        await Should.ThrowAsync<ArgumentNullException>(() => repository.ListAsync((QuerySpecification<Customer>)null!, Ct));
        await Should.ThrowAsync<ArgumentNullException>(() => repository.AddAsync(null!, Ct));
    }

    [Fact]
    public async Task Concurrent_Writers_And_Readers_Should_Not_Corrupt_The_Store()
    {
        InMemoryRepository<Customer> repository = new();

        await Task.WhenAll(Enumerable.Range(0, 8).Select(worker => Task.Run(async () =>
        {
            for (int i = 0; i < 250; i++)
            {
                await repository.AddAsync(new() { Id = worker * 1000 + i, Name = $"c{worker}-{i}", IsActive = i % 2 == 0 }, Ct);
                await repository.CountAsync(Spec.Query<Customer>().Where(c => c.IsActive), Ct);
            }
        }, Ct)));

        (await repository.CountAsync(Ct)).ShouldBe(2000);
        (await repository.CountAsync(Spec.Query<Customer>().Where(c => c.IsActive), Ct)).ShouldBe(1000);
    }
}
