using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it follow-up to FW5: the what-if engine rebuilds a peer conversion (r.Big == (long)(int)(long)...r.Small)
/// with a recursion of its own, one frame per conversion. A chain deep enough to fill the engine's 16 MB stack
/// ended the test process with a stack overflow.
/// </summary>
public class BreakItFollowup2WhatIfDeepConversionTests
{
    // Conversion pairs: 400,000 conversions, past what one frame each fits in 16 MB.
    private const int Pairs = 200_000;

    private sealed class Row
    {
        public long Big { get; set; }
        public int Small { get; set; }
    }

    [Fact]
    public void HowToSatisfy_Of_A_Very_Deeply_Converted_Peer_Should_Suggest_A_Change()
    {
        ParameterExpression r = Expression.Parameter(typeof(Row), "r");
        Expression small = Expression.Property(r, nameof(Row.Small));
        for (int i = 0; i < Pairs; i++)
            small = Expression.Convert(Expression.Convert(small, typeof(long)), typeof(int));

        ISpecification<Row> spec = Spec.Where(Expression.Lambda<Func<Row, bool>>(
            Expression.Equal(Expression.Property(r, nameof(Row.Big)), Expression.Convert(small, typeof(long))), r));

        spec.HowToSatisfy(new Row { Big = 7, Small = 3 }).IsAchievable.ShouldBeTrue();
    }
}
