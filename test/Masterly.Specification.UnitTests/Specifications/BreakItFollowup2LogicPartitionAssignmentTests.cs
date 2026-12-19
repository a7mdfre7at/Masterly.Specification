using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it follow-up FL8, partition safety: a part compiled on its own takes its own copy of the lambda's parameters,
/// so an assignment to a parameter inside a part was lost to the conditions after it. A tree that assigns one of its
/// lambda's parameters is compiled whole.
/// </summary>
public class BreakItFollowup2LogicPartitionAssignmentTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    // r => r.Id != -1 && ... && { r = replacement; true } && ... && r.Id != -3000 && r.Id == 42: over 10,000 nodes. The
    // chain is cut into parts from its start, so the assignment, near the start, is inside a part.
    private static Expression<Func<Row, bool>> AssignsParameterInPart(Row replacement)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression chain = Expression.Constant(true);
        for (int i = 1; i <= 3000; i++)
        {
            chain = Expression.AndAlso(chain, Expression.NotEqual(Expression.Property(row, nameof(Row.Id)), Expression.Constant(-i)));
            if (i == 100)
                chain = Expression.AndAlso(chain,
                    Expression.Block(Expression.Assign(row, Expression.Constant(replacement)), Expression.Constant(true)));
        }

        Expression body = Expression.AndAlso(chain, Expression.Equal(Expression.Property(row, nameof(Row.Id)), Expression.Constant(42)));

        return Expression.Lambda<Func<Row, bool>>(body, row);
    }

    [Fact]
    public void Compile_Of_A_Large_Tree_That_Assigns_Its_Parameter_Should_Keep_The_Assignment()
    {
        Expression<Func<Row, bool>> expression = AssignsParameterInPart(new Row { Id = 42 });

        expression.Compile()(new Row { Id = 1 }).ShouldBeTrue();
        Spec.Where(expression).Compile()(new Row { Id = 1 }).ShouldBeTrue();
    }

    [Fact]
    public void IsSatisfiedBy_Of_A_Large_Tree_That_Assigns_Its_Parameter_Should_Keep_The_Assignment()
    {
        Spec.Where(AssignsParameterInPart(new Row { Id = 42 })).IsSatisfiedBy(new Row { Id = 1 }).ShouldBeTrue();
    }
}
