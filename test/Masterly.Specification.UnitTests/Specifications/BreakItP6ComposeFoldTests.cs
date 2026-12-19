using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 6, area composition-p5-fixes: a fold of operands that pass a query or a lambda as a value.</summary>
public class BreakItP6ComposeFoldTests
{
    private sealed class Row
    {
        public int Id { get; init; }
        public List<Row> Children { get; init; } = [];
    }

    private const int Operands = 5000;

    // Quadratic composition takes several seconds for 5,000 operands of this shape; linear takes milliseconds. (More operands
    // would overflow the stack of Compile() on net8.0.)
    [Fact]
    public void A_Fold_Of_Operands_That_Pass_A_Captured_Query_Should_Compose_In_Linear_Time()
    {
        IQueryable<int> first = new List<int> { 0 }.AsQueryable();
        Expression<Func<Row, bool>> chain = r => first.Contains(r.Id);

        Stopwatch watch = Stopwatch.StartNew();
        for (int i = 1; i < Operands; i++)
        {
            IQueryable<int> ids = new List<int> { i }.AsQueryable();
            chain = chain.Or(r => ids.Contains(r.Id));
        }
        watch.Stop();

        chain.Compile()(new Row { Id = Operands - 1 }).ShouldBeTrue();
        chain.Compile()(new Row { Id = Operands }).ShouldBeFalse();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void A_Fold_Of_Operands_That_Pass_A_Captured_Lambda_Should_Compose_In_Linear_Time()
    {
        Expression<Func<Row, bool>> chain = r => r.Id == 0;

        Stopwatch watch = Stopwatch.StartNew();
        for (int i = 1; i < Operands; i++)
        {
            int value = i;
            Expression<Func<Row, bool>> child = c => c.Id == value;
            chain = chain.Or(r => r.Children.AsQueryable().Any(child));
        }
        watch.Stop();

        chain.Compile()(new Row { Id = -1, Children = [new Row { Id = Operands - 1 }] }).ShouldBeTrue();
        chain.Compile()(new Row { Id = -1, Children = [new Row { Id = Operands }] }).ShouldBeFalse();
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
    }
}
