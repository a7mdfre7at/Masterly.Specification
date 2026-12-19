using Shouldly;

namespace Masterly.Specification.UnitTests;

public class AsyncSpecificationTests
{
    private record User(string Email, bool IsActive);

    private static readonly User Taken = new("taken@example.com", true);
    private static readonly User Free = new("free@example.com", true);
    private static readonly User Inactive = new("inactive@example.com", false);

    private int _lookups;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IAsyncSpecification<User> EmailIsUnique()
    {
        return AsyncSpec.Create<User>(async (user, _) =>
        {
            _lookups++;
            await Task.Yield();
            return user.Email != "taken@example.com";
        });
    }

    private static readonly ISpecification<User> Active = Spec.Where<User>(u => u.IsActive);

    [Fact]
    public async Task Create_Should_Evaluate_The_Delegate()
    {
        IAsyncSpecification<User> unique = EmailIsUnique();

        (await unique.IsSatisfiedByAsync(Free, Ct)).ShouldBeTrue();
        (await unique.IsSatisfiedByAsync(Taken, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Create_Should_Accept_A_Task_Returning_Delegate()
    {
        IAsyncSpecification<User> spec = AsyncSpec.Create<User>(user => Task.FromResult(user.IsActive));

        (await spec.IsSatisfiedByAsync(Free, Ct)).ShouldBeTrue();
        (await spec.IsSatisfiedByAsync(Inactive, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task ToAsync_Should_Adapt_A_Synchronous_Specification()
    {
        IAsyncSpecification<User> active = Active.ToAsync();

        (await active.IsSatisfiedByAsync(Free, Ct)).ShouldBeTrue();
        (await active.IsSatisfiedByAsync(Inactive, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task And_Should_Skip_The_Second_Check_When_The_First_Fails()
    {
        IAsyncSpecification<User> spec = Active.ToAsync().And(EmailIsUnique());

        (await spec.IsSatisfiedByAsync(Inactive, Ct)).ShouldBeFalse();
        _lookups.ShouldBe(0);

        (await spec.IsSatisfiedByAsync(Free, Ct)).ShouldBeTrue();
        _lookups.ShouldBe(1);
    }

    [Fact]
    public async Task Or_Should_Skip_The_Second_Check_When_The_First_Passes()
    {
        IAsyncSpecification<User> spec = Active.ToAsync().Or(EmailIsUnique());

        (await spec.IsSatisfiedByAsync(Taken, Ct)).ShouldBeTrue();
        _lookups.ShouldBe(0);

        (await spec.IsSatisfiedByAsync(Inactive, Ct)).ShouldBeTrue();
        _lookups.ShouldBe(1);
    }

    [Fact]
    public async Task And_And_Or_Should_Accept_A_Synchronous_Specification_On_The_Right()
    {
        (await EmailIsUnique().And(Active).IsSatisfiedByAsync(Inactive, Ct)).ShouldBeFalse();
        (await EmailIsUnique().Or(Active).IsSatisfiedByAsync(Taken, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Not_Should_Negate_The_Outcome()
    {
        IAsyncSpecification<User> taken = EmailIsUnique().Not();

        (await taken.IsSatisfiedByAsync(Taken, Ct)).ShouldBeTrue();
        (await taken.IsSatisfiedByAsync(Free, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task All_And_AnyOf_Should_Combine_Several_Specifications()
    {
        IAsyncSpecification<User> all = AsyncSpec.All(Active.ToAsync(), EmailIsUnique(), AsyncSpec.Create<User>(u => Task.FromResult(u.Email.EndsWith(".com"))));
        IAsyncSpecification<User> any = AsyncSpec.AnyOf(Active.ToAsync().Not(), EmailIsUnique().Not());

        (await all.IsSatisfiedByAsync(Free, Ct)).ShouldBeTrue();
        (await all.IsSatisfiedByAsync(Taken, Ct)).ShouldBeFalse();
        (await any.IsSatisfiedByAsync(Taken, Ct)).ShouldBeTrue();
        (await any.IsSatisfiedByAsync(Free, Ct)).ShouldBeFalse();
    }

    [Fact]
    public void All_Should_Reject_Empty_Or_Null_Input()
    {
        Should.Throw<ArgumentException>(() => AsyncSpec.All<User>());
        Should.Throw<ArgumentException>(() => AsyncSpec.AnyOf<User>(EmailIsUnique(), null!));
    }

    [Fact]
    public async Task WhereAsync_Should_Filter_A_Sequence()
    {
        List<string> emails = [];

        await foreach (User user in new[] { Taken, Free, Inactive }.WhereAsync(Active.ToAsync().And(EmailIsUnique()), Ct))
            emails.Add(user.Email);

        emails.ShouldBe(["free@example.com"]);
    }

    [Fact]
    public async Task WhereAsync_Should_Filter_An_Async_Stream()
    {
        List<string> emails = [];

        await foreach (User user in Stream().WhereAsync(EmailIsUnique(), Ct))
            emails.Add(user.Email);

        emails.ShouldBe(["free@example.com", "inactive@example.com"]);

        static async IAsyncEnumerable<User> Stream()
        {
            yield return Taken;
            await Task.Yield();
            yield return Free;
            yield return Inactive;
        }
    }

    [Fact]
    public async Task IsSatisfiedByAllAsync_And_AnyAsync_Should_Stop_Early()
    {
        IAsyncSpecification<User> unique = EmailIsUnique();

        (await unique.IsSatisfiedByAllAsync([Taken, Free, Inactive], Ct)).ShouldBeFalse();
        _lookups.ShouldBe(1);

        (await unique.IsSatisfiedByAnyAsync([Taken, Free, Inactive], Ct)).ShouldBeTrue();
        _lookups.ShouldBe(3);
    }

    [Fact]
    public async Task Evaluation_Should_Honour_Cancellation()
    {
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            async () => await Active.ToAsync().And(EmailIsUnique()).IsSatisfiedByAsync(Free, cancellation.Token));
    }

    [Fact]
    public async Task An_Async_Specification_For_A_Base_Type_Should_Apply_To_A_Derived_Type()
    {
        IAsyncSpecification<object> notNull = AsyncSpec.Create<object>(value => Task.FromResult(value != null));

        // IAsyncSpecification<in T> is contravariant.
        IAsyncSpecification<User> forUsers = notNull;

        (await forUsers.IsSatisfiedByAsync(Free, Ct)).ShouldBeTrue();
    }
}
