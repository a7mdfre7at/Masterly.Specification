using Shouldly;

namespace Masterly.Specification.UnitTests;

public class AsyncCoverageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly IAsyncSpecification<int> Positive = AsyncSpec.Create<int>(async (n, _) =>
    {
        await Task.Yield();
        return n > 0;
    });

    private static async IAsyncEnumerable<int> Stream(params int[] values)
    {
        foreach (int value in values)
        {
            await Task.Yield();
            yield return value;
        }
    }

    private static async Task<List<int>> Collect(IAsyncEnumerable<int> source)
    {
        List<int> result = [];
        await foreach (int value in source)
            result.Add(value);
        return result;
    }

    [Fact]
    public void Factories_And_Adapters_Should_Reject_Null_Arguments()
    {
        Should.Throw<ArgumentNullException>(() => AsyncSpec.Create((Func<int, CancellationToken, ValueTask<bool>>)null!))
            .ParamName.ShouldBe("predicate");
        Should.Throw<ArgumentNullException>(() => ((ISpecification<int>)null!).ToAsync()).ParamName.ShouldBe("specification");
        Should.Throw<ArgumentNullException>(() => ((IAsyncSpecification<int>)null!).Not()).ParamName.ShouldBe("specification");
    }

    [Fact]
    public async Task WhereAsync_Should_Reject_Null_Arguments_When_Enumerated()
    {
        (await Should.ThrowAsync<ArgumentNullException>(() => Collect(((IAsyncEnumerable<int>)null!).WhereAsync(Positive, Ct))))
            .ParamName.ShouldBe("source");
        (await Should.ThrowAsync<ArgumentNullException>(() => Collect(Stream(1).WhereAsync(null!, Ct))))
            .ParamName.ShouldBe("specification");
        (await Should.ThrowAsync<ArgumentNullException>(() => Collect(((IEnumerable<int>)null!).WhereAsync(Positive, Ct))))
            .ParamName.ShouldBe("source");
        (await Should.ThrowAsync<ArgumentNullException>(() => Collect(new[] { 1 }.WhereAsync(null!, Ct))))
            .ParamName.ShouldBe("specification");
    }

    [Fact]
    public async Task WhereAsync_Should_Yield_Nothing_When_No_Element_Matches()
    {
        (await Collect(Stream(-1, -2, 0).WhereAsync(Positive, Ct))).ShouldBeEmpty();
        (await Collect(new[] { -1, -2, 0 }.WhereAsync(Positive, Ct))).ShouldBeEmpty();
        (await Collect(Stream().WhereAsync(Positive, Ct))).ShouldBeEmpty();
    }

    [Fact]
    public async Task WhereAsync_Should_Keep_The_Order_Of_Matching_Elements()
    {
        (await Collect(Stream(3, -1, 2, 0, 1).WhereAsync(Positive, Ct))).ShouldBe([3, 2, 1]);
        (await Collect(new[] { 3, -1, 2, 0, 1 }.WhereAsync(Positive, Ct))).ShouldBe([3, 2, 1]);
    }

    [Fact]
    public async Task WhereAsync_Over_A_Sequence_Should_Stop_When_Cancelled()
    {
        using CancellationTokenSource cancellation = new();
        List<int> seen = [];

        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            await foreach (int value in new[] { 1, 2, 3 }.WhereAsync(Positive, cancellation.Token))
            {
                seen.Add(value);
                await cancellation.CancelAsync();
            }
        });

        seen.ShouldBe([1]);
    }

    [Fact]
    public async Task WhereAsync_Over_A_Stream_Should_Stop_When_Cancelled()
    {
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        IAsyncSpecification<int> honoursToken = AsyncSpec.Create<int>((n, token) =>
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult(true);
        });

        await Should.ThrowAsync<OperationCanceledException>(() => Collect(Stream(1, 2).WhereAsync(honoursToken, cancellation.Token)));
    }

    [Fact]
    public async Task IsSatisfiedByAllAsync_Should_Be_True_When_Every_Element_Matches()
    {
        (await Positive.IsSatisfiedByAllAsync([1, 2, 3], Ct)).ShouldBeTrue();
        (await Positive.IsSatisfiedByAllAsync([], Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task IsSatisfiedByAnyAsync_Should_Be_False_When_No_Element_Matches()
    {
        (await Positive.IsSatisfiedByAnyAsync([-1, 0, -3], Ct)).ShouldBeFalse();
        (await Positive.IsSatisfiedByAnyAsync([], Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Quantifiers_Should_Reject_Null_Arguments()
    {
        (await Should.ThrowAsync<ArgumentNullException>(async () => await ((IAsyncSpecification<int>)null!).IsSatisfiedByAllAsync([1], Ct)))
            .ParamName.ShouldBe("specification");
        (await Should.ThrowAsync<ArgumentNullException>(async () => await Positive.IsSatisfiedByAllAsync(null!, Ct)))
            .ParamName.ShouldBe("items");
        (await Should.ThrowAsync<ArgumentNullException>(async () => await ((IAsyncSpecification<int>)null!).IsSatisfiedByAnyAsync([1], Ct)))
            .ParamName.ShouldBe("specification");
        (await Should.ThrowAsync<ArgumentNullException>(async () => await Positive.IsSatisfiedByAnyAsync(null!, Ct)))
            .ParamName.ShouldBe("items");
    }

    [Fact]
    public async Task Combinators_Should_Reject_Null_Arguments()
    {
        Should.Throw<ArgumentNullException>(() => Positive.And((ISpecification<int>)null!)).ParamName.ShouldBe("second");
        Should.Throw<ArgumentNullException>(() => ((IAsyncSpecification<int>)null!).And(Spec.Any<int>())).ParamName.ShouldBe("first");
        Should.Throw<ArgumentNullException>(() => Positive.Or((IAsyncSpecification<int>)null!)).ParamName.ShouldBe("second");
        Should.Throw<ArgumentNullException>(() => ((IAsyncSpecification<int>)null!).Or(Positive)).ParamName.ShouldBe("first");
        Should.Throw<ArgumentNullException>(() => ((IAsyncSpecification<int>)null!).Or(Spec.Any<int>())).ParamName.ShouldBe("first");
        Should.Throw<ArgumentNullException>(() => AsyncSpec.All<int>(null!)).ParamName.ShouldBe("specifications");

        (await Positive.Or(Spec.Where<int>(n => n == 0)).IsSatisfiedByAsync(0, Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task WhereAsync_Should_Dispose_The_Source_When_The_Consumer_Stops_Early()
    {
        bool streamDisposed = false;
        bool sequenceDisposed = false;

        async IAsyncEnumerable<int> TrackedStream()
        {
            try
            {
                for (int i = 1; i <= 5; i++)
                {
                    await Task.Yield();
                    yield return i;
                }
            }
            finally
            {
                streamDisposed = true;
            }
        }

        IEnumerable<int> TrackedSequence()
        {
            try
            {
                for (int i = 1; i <= 5; i++)
                    yield return i;
            }
            finally
            {
                sequenceDisposed = true;
            }
        }

        await foreach (int value in TrackedStream().WhereAsync(Positive, Ct))
        {
            value.ShouldBe(1);
            break;
        }

        await foreach (int value in TrackedSequence().WhereAsync(Positive, Ct))
        {
            value.ShouldBe(1);
            break;
        }

        streamDisposed.ShouldBeTrue();
        sequenceDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task WhereAsync_Should_Honour_A_Token_Supplied_Through_WithCancellation()
    {
        IAsyncSpecification<int> honoursToken = AsyncSpec.Create<int>((n, token) =>
        {
            token.ThrowIfCancellationRequested();
            return ValueTask.FromResult(n > 0);
        });

        using CancellationTokenSource live = new();
        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        // Only the enumerator token.
        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            await foreach (int _ in Stream(1).WhereAsync(honoursToken).WithCancellation(cancelled.Token)) { }
        });
        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            await foreach (int _ in new[] { 1 }.WhereAsync(honoursToken).WithCancellation(cancelled.Token)) { }
        });

        // Two different tokens are linked: cancelling either one stops the enumeration.
        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            await foreach (int _ in Stream(1).WhereAsync(honoursToken, live.Token).WithCancellation(cancelled.Token)) { }
        });
        await Should.ThrowAsync<OperationCanceledException>(async () =>
        {
            await foreach (int _ in new[] { 1 }.WhereAsync(honoursToken, cancelled.Token).WithCancellation(live.Token)) { }
        });

        // Linked tokens that are never cancelled let every matching element through.
        List<int> values = [];
        await foreach (int value in Stream(2, -1, 3).WhereAsync(honoursToken, live.Token).WithCancellation(Ct))
            values.Add(value);
        await foreach (int value in new[] { 4, -1 }.WhereAsync(honoursToken, live.Token).WithCancellation(Ct))
            values.Add(value);

        values.ShouldBe([2, 3, 4]);
    }
}
