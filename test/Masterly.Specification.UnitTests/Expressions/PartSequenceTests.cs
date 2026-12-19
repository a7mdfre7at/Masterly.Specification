using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// A large expression is compiled in parts. Parts along the left operands run one after another instead of calling each
/// other, so the stack a call needs does not grow with the size of the expression: 100,000 scorecard criteria used to
/// need 1.5 MB on .NET 8 for Linux. A part must still run only when, and in the order that, its subtree would have.
/// </summary>
public class PartSequenceTests
{
    private const int Operands = 100000;
    private const int SmallStack = 256 * 1024;

    private sealed class Row
    {
        public int Id { get; set; }
        public string? Name { get; set; }
        public List<int> Log { get; } = [];

        public int Record(int value)
        {
            Log.Add(value);
            return value;
        }
    }

    private static bool CallOnSmallStack(Func<Row, bool> predicate, int id)
    {
        bool result = false;
        Thread thread = new(() => result = predicate(new Row { Id = id }), SmallStack);
        thread.Start();
        thread.Join();
        return result;
    }

    private static IEnumerable<ISpecification<Row>> Leaves() =>
        Enumerable.Range(0, Operands).Select(id => Spec.Where<Row>(r => r.Id == id));

    private static Func<Row, bool> Compile(Expression body, ParameterExpression row) =>
        Spec.Where(Expression.Lambda<Func<Row, bool>>(body, row)).Compile();

    // row.Record(from) + row.Record(from + 1) + ..., left-nested.
    private static Expression RecordedSum(ParameterExpression row, int from, int count) =>
        Enumerable.Range(from, count)
            .Select(i => (Expression)Expression.Call(row, nameof(Row.Record), null, Expression.Constant(i)))
            .Aggregate(Expression.Add);

    [Fact]
    public void A_Scorecard_Threshold_Over_100000_Criteria_Should_Run_On_A_256_KB_Stack()
    {
        Scorecard<Row> scorecard = Scorecard.For<Row>();
        foreach (ISpecification<Row> leaf in Leaves())
            scorecard.Add(leaf, 1);

        Func<Row, bool> compiled = scorecard.AtLeast(1).Compile();

        CallOnSmallStack(compiled, Operands - 1).ShouldBeTrue();
        CallOnSmallStack(compiled, 0).ShouldBeTrue();
        CallOnSmallStack(compiled, -1).ShouldBeFalse();
    }

    [Fact]
    public void AtLeast_Over_100000_Operands_Should_Run_On_A_256_KB_Stack()
    {
        Func<Row, bool> compiled = Specifications.AtLeast(1, Leaves()).Compile();

        CallOnSmallStack(compiled, Operands - 1).ShouldBeTrue();
        CallOnSmallStack(compiled, -1).ShouldBeFalse();
    }

    [Fact]
    public void Parts_Should_Evaluate_Each_Operand_Once_And_In_Order()
    {
        const int count = 20000;
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Func<Row, bool> compiled = Compile(
            Expression.Equal(RecordedSum(row, 0, count), Expression.Constant(Enumerable.Range(0, count).Sum())), row);

        Row tested = new();
        compiled(tested).ShouldBeTrue();

        tested.Log.ShouldBe(Enumerable.Range(0, count));
    }

    // The right operand's parts may not run before the left operand, whose value is pending meanwhile.
    [Fact]
    public void Parts_Of_A_Right_Operand_Should_Run_After_The_Left_Operand()
    {
        const int count = 20000;
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Func<Row, bool> compiled = Compile(
            Expression.LessThan(RecordedSum(row, 0, count), RecordedSum(row, count, count)), row);

        Row tested = new();
        compiled(tested).ShouldBeTrue();

        tested.Log.ShouldBe(Enumerable.Range(0, 2 * count));
    }

    [Fact]
    public void Parts_Behind_A_Guard_Should_Not_Run_When_The_Guard_Fails()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression name = Expression.Property(row, nameof(Row.Name));
        Expression lengths = Enumerable.Range(0, 20000)
            .Select(_ => (Expression)Expression.Property(name, nameof(string.Length)))
            .Aggregate(Expression.Add);
        Func<Row, bool> compiled = Compile(
            Expression.AndAlso(
                Expression.NotEqual(name, Expression.Constant(null, typeof(string))),
                Expression.Equal(lengths, Expression.Constant(60000))), row);

        compiled(new Row()).ShouldBeFalse();
        compiled(new Row { Name = "abc" }).ShouldBeTrue();
        compiled(new Row { Name = "abcd" }).ShouldBeFalse();
    }

    [Fact]
    public void Parts_Of_A_Conditional_Should_Run_Only_In_The_Chosen_Branch()
    {
        const int count = 12000;
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Func<Row, bool> compiled = Compile(
            Expression.NotEqual(
                Expression.Condition(
                    Expression.Equal(Expression.Property(row, nameof(Row.Id)), Expression.Constant(1)),
                    RecordedSum(row, 0, count),
                    RecordedSum(row, count, count)),
                Expression.Constant(-1)), row);

        Row first = new() { Id = 1 };
        compiled(first).ShouldBeTrue();
        first.Log.ShouldBe(Enumerable.Range(0, count));

        Row second = new() { Id = 2 };
        compiled(second).ShouldBeTrue();
        second.Log.ShouldBe(Enumerable.Range(count, count));
    }

    // The value passed from part to part changes type where the sum is widened.
    [Fact]
    public void Parts_Should_Pass_On_Values_Of_Different_Types()
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression sum = Enumerable.Repeat(id, 20000).Aggregate(Expression.Add);
        Expression wide = Enumerable.Repeat<Expression>(Expression.Convert(id, typeof(long)), 20000)
            .Aggregate<Expression, Expression>(Expression.Convert(sum, typeof(long)), Expression.Add);
        Func<Row, bool> compiled = Compile(Expression.Equal(wide, Expression.Constant(80000L)), row);

        compiled(new Row { Id = 2 }).ShouldBeTrue();
        compiled(new Row { Id = 3 }).ShouldBeFalse();
    }
}
