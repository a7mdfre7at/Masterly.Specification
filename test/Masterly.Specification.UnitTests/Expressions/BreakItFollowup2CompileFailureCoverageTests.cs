using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>An expression that cannot be compiled fails on the caller's thread, not on the one StackGuard compiles on.</summary>
public class BreakItFollowup2CompileFailureCoverageTests
{
    private sealed class Row
    {
        public int Id { get; set; }
    }

    // r => other.Id == 1, where nothing declares other.
    private static Expression<Func<Row, bool>> ReadingAnUndeclaredParameter() => Expression.Lambda<Func<Row, bool>>(
        Expression.Equal(Expression.Property(Expression.Parameter(typeof(Row), "other"), nameof(Row.Id)), Expression.Constant(1)),
        Expression.Parameter(typeof(Row), "r"));

    [Fact]
    public void Compile_Should_Throw_The_Compilers_Exception_To_The_Caller()
    {
        ISpecification<Row> specification = new ExpressionSpecification<Row>(ReadingAnUndeclaredParameter());

        Should.Throw<InvalidOperationException>(() => specification.Compile()).Message.ShouldContain("other");
        Should.Throw<InvalidOperationException>(() => specification.IsSatisfiedBy(new Row())).Message.ShouldContain("other");
    }
}
