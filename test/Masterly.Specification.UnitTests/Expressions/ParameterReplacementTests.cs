using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// The counting, conditional and property specifications put expressions with parameters of their own into one lambda.
/// A nested lambda may declare the very parameter being replaced; what it reads is then its own.
/// </summary>
public class ParameterReplacementTests
{
    private sealed record Node(int Value, params Node[] Children);

    private static readonly Node Match = new(1, new Node(5), new Node(6));
    private static readonly Node NoChildMatch = new(1, new Node(1));
    private static readonly Node NoValueMatch = new(9, new Node(5));

    // x => x.Value < 5 && x.Children.Any(x => x.Value >= 5), where both lambdas declare the same parameter object.
    private static Expression<Func<Node, bool>> Shadowing()
    {
        ParameterExpression x = Expression.Parameter(typeof(Node), "x");
        Expression value = Expression.Property(x, nameof(Node.Value));
        Expression any = Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [typeof(Node)],
            Expression.Property(x, nameof(Node.Children)),
            Expression.Lambda<Func<Node, bool>>(Expression.GreaterThanOrEqual(value, Expression.Constant(5)), x));

        return Expression.Lambda<Func<Node, bool>>(Expression.AndAlso(Expression.LessThan(value, Expression.Constant(5)), any), x);
    }

    public static TheoryData<string> Shapes => ["Exactly", "AtLeast", "AtMost", "WhenTrue", "WhenFalse"];

    private static ISpecification<Node> Wrap(string shape, ISpecification<Node> inner) => shape switch
    {
        "Exactly" => Specifications.Exactly(1, inner),
        "AtLeast" => Specifications.AtLeast(1, inner),
        "AtMost" => Specifications.AtMost(0, inner).Not(),
        "WhenTrue" => new ConditionalSpecification<Node>(static _ => true, inner, Spec.None<Node>()),
        _ => new ConditionalSpecification<Node>(static _ => false, Spec.None<Node>(), inner)
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_Shadowed_Parameter_Should_Keep_Its_Own_Reads(string shape)
    {
        ISpecification<Node> specification = Wrap(shape, Spec.Where(Shadowing()));
        Func<Node, bool> compiled = specification.ToExpression().Compile();

        new[] { Match, NoChildMatch, NoValueMatch }.Select(specification.IsSatisfiedBy).ShouldBe([true, false, false]);
        new[] { Match, NoChildMatch, NoValueMatch }.Select(compiled).ShouldBe([true, false, false]);
    }

    [Fact]
    public void Matches_Should_Keep_The_Reads_Of_A_Shadowed_Parameter()
    {
        ISpecification<Node[]> specification = Property<Node[]>.For(nodes => nodes[0]).Matches(Shadowing());

        specification.IsSatisfiedBy([Match]).ShouldBeTrue();
        specification.IsSatisfiedBy([NoChildMatch]).ShouldBeFalse();
        specification.IsSatisfiedBy([NoValueMatch]).ShouldBeFalse();
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void A_Deep_Operand_Should_Be_Rebound_On_A_Small_Stack(string shape)
    {
        // One expression 20,000 levels deep, so the visitor that replaces the parameter walks all of it.
        ParameterExpression x = Expression.Parameter(typeof(Node), "x");
        Expression body = Expression.Constant(true);
        for (int i = 0; i < 20_000; i++)
            body = Expression.AndAlso(body, Expression.GreaterThan(Expression.Property(x, nameof(Node.Value)), Expression.Constant(0)));
        ISpecification<Node> specification = Wrap(shape, Spec.Where(Expression.Lambda<Func<Node, bool>>(body, x)));
        Expression<Func<Node, bool>>? built = null;

        Thread thread = new(() => built = specification.ToExpression(), 512 * 1024);
        thread.Start();
        thread.Join();

        built.ShouldNotBeNull().Parameters.Count.ShouldBe(1);
    }
}
