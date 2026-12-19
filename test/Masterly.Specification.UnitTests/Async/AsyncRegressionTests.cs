using Shouldly;

namespace Masterly.Specification.UnitTests;

public class AsyncRegressionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task All_And_AnyOf_Should_Not_Follow_Later_Changes_To_The_Callers_Array()
    {
        IAsyncSpecification<int> positive = AsyncSpec.Create<int>(n => Task.FromResult(n > 0));
        IAsyncSpecification<int> never = AsyncSpec.Create<int>(_ => Task.FromResult(false));
        IAsyncSpecification<int>[] parts = [positive, positive];

        IAsyncSpecification<int> all = AsyncSpec.All(parts);
        IAsyncSpecification<int> any = AsyncSpec.AnyOf(parts);
        parts[1] = never;
        parts[0] = never;

        (await all.IsSatisfiedByAsync(5, Ct)).ShouldBeTrue();
        (await any.IsSatisfiedByAsync(5, Ct)).ShouldBeTrue();
    }

    [Fact]
    public void Async_Combinators_Should_Reject_Null_Arguments()
    {
        IAsyncSpecification<int> positive = AsyncSpec.Create<int>(n => Task.FromResult(n > 0));

        Should.Throw<ArgumentNullException>(() => positive.And((IAsyncSpecification<int>)null!));
        Should.Throw<ArgumentNullException>(() => positive.Or((ISpecification<int>)null!));
        Should.Throw<ArgumentNullException>(() => ((IAsyncSpecification<int>)null!).And(positive));
    }
}
