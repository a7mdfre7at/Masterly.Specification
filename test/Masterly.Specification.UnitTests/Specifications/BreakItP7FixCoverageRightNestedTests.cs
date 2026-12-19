using System.Diagnostics;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Covers the fix for BI-7.26: composing a small part with a large one rebinds the small one onto the large one's
/// parameter, so chains nested on the right, with any of the operators and alternating them, build in linear time and
/// keep their meaning, the order their operands' ToExpression() is called and the order operands are evaluated in.
/// </summary>
[Collection("BreakItP7FixCoverageRightNested")]
public class BreakItP7FixCoverageRightNestedTests(ITestOutputHelper output)
{
    public sealed class Bits
    {
        public int Value { get; set; }
        public List<int> Items { get; set; } = [];
    }

    [ThreadStatic] private static List<int>? _evaluated;

    public static bool Probe(int index, Bits bits)
    {
        _evaluated?.Add(index);
        return (bits.Value & (1 << index)) != 0;
    }

    private sealed class Leaf(int index, List<int> built) : Specification<Bits>
    {
        public override Expression<Func<Bits, bool>> ToExpression()
        {
            built.Add(index);
            int i = index;
            return b => Probe(i, b);
        }
    }

    private abstract record Node;
    private sealed record L(int Index) : Node;
    private sealed record U(string Op, Node Inner) : Node;
    private sealed record B(string Op, Node Left, Node Right) : Node;

    private static readonly string[] Binary = ["And", "Or", "AndNot", "Xor", "Implies", "Iff", "Nand", "Nor"];

    // Deep on the right, shallow on the left.
    private static Node RightSpine(Random random, int depth, int variables)
    {
        if (depth == 0 || random.Next(20) == 0)
            return new L(random.Next(variables));

        int pick = random.Next(12);
        if (pick == 0) return new U("Not", RightSpine(random, depth - 1, variables));
        if (pick == 1) return new U("Named", RightSpine(random, depth - 1, variables));
        Node left = random.Next(3) == 0 ? RightSpine(random, Math.Min(depth - 1, 2), variables) : new L(random.Next(variables));
        return new B(Binary[random.Next(Binary.Length)], left, RightSpine(random, depth - 1, variables));
    }

    private static ISpecification<Bits> Build(Node node, List<int> built)
    {
        // Built from the bottom of the right spine up, so the model's depth costs no stack.
        Stack<Node> spine = new();
        while (node is B or U)
        {
            spine.Push(node);
            node = node is B b ? b.Right : ((U)node).Inner;
        }

        ISpecification<Bits> result = new Leaf(((L)node).Index, built);
        while (spine.TryPop(out Node? outer))
        {
            result = outer switch
            {
                U { Op: "Not" } => result.Not(),
                U => result.Named("n"),
                B b => b.Op switch
                {
                    "And" => Build(b.Left, built).And(result),
                    "Or" => Build(b.Left, built).Or(result),
                    "AndNot" => Build(b.Left, built).AndNot(result),
                    "Xor" => Build(b.Left, built).Xor(result),
                    "Implies" => Build(b.Left, built).Implies(result),
                    "Iff" => Build(b.Left, built).Iff(result),
                    "Nand" => Build(b.Left, built).Nand(result),
                    _ => Build(b.Left, built).Nor(result),
                },
                _ => throw new InvalidOperationException()
            };
        }

        return result;
    }

    private static void ExpectedBuildOrder(Node node, List<int> order)
    {
        switch (node)
        {
            case L leaf: order.Add(leaf.Index); break;
            case U u: ExpectedBuildOrder(u.Inner, order); break;
            case B { Op: "AndNot" } b: ExpectedBuildOrder(b.Right, order); ExpectedBuildOrder(b.Left, order); break;
            case B b: ExpectedBuildOrder(b.Left, order); ExpectedBuildOrder(b.Right, order); break;
        }
    }

    private static bool Truth(Node node, int value, List<int>? evaluated)
    {
        switch (node)
        {
            case L leaf:
                evaluated?.Add(leaf.Index);
                return (value & (1 << leaf.Index)) != 0;
            case U { Op: "Not" } u: return !Truth(u.Inner, value, evaluated);
            case U u: return Truth(u.Inner, value, evaluated);
            case B b:
                switch (b.Op)
                {
                    case "And": return Truth(b.Left, value, evaluated) && Truth(b.Right, value, evaluated);
                    case "Or": return Truth(b.Left, value, evaluated) || Truth(b.Right, value, evaluated);
                    case "AndNot": return Truth(b.Left, value, evaluated) && !Truth(b.Right, value, evaluated);
                    case "Implies": return !Truth(b.Left, value, evaluated) || Truth(b.Right, value, evaluated);
                    case "Nand": return !(Truth(b.Left, value, evaluated) && Truth(b.Right, value, evaluated));
                    case "Nor": return !(Truth(b.Left, value, evaluated) || Truth(b.Right, value, evaluated));
                    case "Xor": return Truth(b.Left, value, null) != Truth(b.Right, value, null);
                    default: return Truth(b.Left, value, null) == Truth(b.Right, value, null);
                }
        }

        throw new InvalidOperationException();
    }

    private static bool HasXorOrIff(Node node) => node switch
    {
        L => false,
        U u => HasXorOrIff(u.Inner),
        B b => b.Op is "Xor" or "Iff" || HasXorOrIff(b.Left) || HasXorOrIff(b.Right),
        _ => false
    };

    private static void OnLargeStack(Action action)
    {
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { action(); }
            catch (Exception exception) { failure = exception; }
        }, 256 * 1024 * 1024);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new Exception(failure.ToString());
    }

    [Theory]
    [InlineData(12, 200)]
    [InlineData(60, 60)]
    [InlineData(400, 8)]
    public void Right_Nested_Trees_Should_Keep_Meaning_Build_Order_And_Evaluation_Order(int depth, int trees)
    {
        OnLargeStack(() =>
        {
            const int Variables = 6;
            Random random = new(4242 + depth);
            for (int t = 0; t < trees; t++)
            {
                Node tree = RightSpine(random, depth, Variables);
                List<int> built = [];
                ISpecification<Bits> specification = Build(tree, built);

                built.Clear();
                Expression<Func<Bits, bool>> expression = specification.ToExpression();
                List<int> expected = [];
                ExpectedBuildOrder(tree, expected);
                built.ShouldBe(expected, $"build order of tree {t}");

                Func<Bits, bool> compiled = expression.Compile();
                bool orderComparable = !HasXorOrIff(tree);
                for (int value = 0; value < 1 << Variables; value++)
                {
                    List<int> reference = [];
                    bool truth = Truth(tree, value, reference);
                    _evaluated = [];
                    compiled(new Bits { Value = value }).ShouldBe(truth, $"tree {t}, value {value}");
                    if (orderComparable)
                        _evaluated.ShouldBe(reference, $"evaluation order of tree {t}, value {value}");
                    _evaluated = null;
                }

                specification.IsSatisfiedBy(new Bits { Value = t % (1 << Variables) }).ShouldBe(Truth(tree, t % (1 << Variables), null));
            }
        });
    }

    // Every operator in turn, each with a leaf on the left and the rest on the right.
    private static ISpecification<Bits> Alternating(int n)
    {
        List<int> built = [];
        ISpecification<Bits> spec = new Leaf(0, built);
        for (int i = 0; i < n; i++)
        {
            ISpecification<Bits> leaf = new Leaf(i % 6, built);
            spec = (i % 10) switch
            {
                0 => leaf.And(spec),
                1 => leaf.Or(spec),
                2 => leaf.AndNot(spec),
                3 => leaf.Xor(spec),
                4 => leaf.Implies(spec),
                5 => leaf.Iff(spec),
                6 => leaf.Nand(spec),
                7 => leaf.Nor(spec),
                8 => spec.Not(),
                _ => spec.Named("n")
            };
        }

        return spec;
    }

    // The best of three runs after a warm-up, so that a pause caused by other tests weighs less.
    private long Milliseconds(string label, Action action)
    {
        action();
        long best = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            Stopwatch watch = Stopwatch.StartNew();
            action();
            best = Math.Min(best, watch.ElapsedMilliseconds);
        }

        output.WriteLine($"{label}: {best} ms");
        return best;
    }

    [Fact]
    public void ToExpression_Of_A_Right_Nested_Chain_Alternating_Every_Operator_Should_Take_Time_In_Proportion_To_Its_Length()
    {
        ISpecification<Bits> small = Alternating(1000);
        ISpecification<Bits> large = Alternating(4000);

        long at1000 = Milliseconds("alternating 1000", () => small.ToExpression());
        long at4000 = Milliseconds("alternating 4000", () => large.ToExpression());

        at4000.ShouldBeLessThan(8 * at1000 + 200, "four times the operands took more than eight times as long");
    }

    [Theory]
    [InlineData("Xor")]
    [InlineData("Iff")]
    [InlineData("AndNot")]
    [InlineData("Nand")]
    [InlineData("Nor")]
    [InlineData("Or")]
    public void ToExpression_Of_A_Right_Nested_Chain_Of_One_Operator_Should_Take_Time_In_Proportion_To_Its_Length(string op)
    {
        static ISpecification<Bits> Chain(int n, string op)
        {
            List<int> built = [];
            ISpecification<Bits> spec = new Leaf(0, built);
            for (int i = 0; i < n; i++)
            {
                ISpecification<Bits> leaf = new Leaf(i % 6, built);
                spec = op switch
                {
                    "Xor" => leaf.Xor(spec),
                    "Iff" => leaf.Iff(spec),
                    "AndNot" => leaf.AndNot(spec),
                    "Nand" => leaf.Nand(spec),
                    "Nor" => leaf.Nor(spec),
                    _ => leaf.Or(spec)
                };
            }

            return spec;
        }

        ISpecification<Bits> small = Chain(1000, op);
        ISpecification<Bits> large = Chain(4000, op);

        long at1000 = Milliseconds($"right {op} 1000", () => small.ToExpression());
        long at4000 = Milliseconds($"right {op} 4000", () => large.ToExpression());

        at4000.ShouldBeLessThan(8 * at1000 + 200, "four times the operands took more than eight times as long");
    }

    // The small operand passes a lambda as a value, so it cannot be rebound onto the large operand's own parameter:
    // the merged lambda gets fresh parameters, and the next operand is rebound onto those.
    [Fact]
    public void Right_Nested_Chain_With_An_Operand_Passing_A_Lambda_Should_Keep_Its_Meaning()
    {
        Expression<Func<int, bool>> positive = i => i > 0;
        ISpecification<Bits> passesLambda = Spec.Where<Bits>(b => b.Items.AsQueryable().Any(positive));
        ISpecification<Bits> rest = Spec.Where<Bits>(b => b.Value > 1).And(Spec.Where<Bits>(b => b.Value < 10));
        ISpecification<Bits> specification = Spec.Where<Bits>(b => b.Value != 5).And(passesLambda.And(rest));

        Expression<Func<Bits, bool>> expression = specification.ToExpression();
        List<Bits> rows =
        [
            new() { Value = 3, Items = [1] },
            new() { Value = 3, Items = [-1] },
            new() { Value = 5, Items = [1] },
            new() { Value = 12, Items = [1] },
            new() { Value = 9, Items = [0, 2] }
        ];

        rows.AsQueryable().Where(expression).Select(r => r.Value).ShouldBe([3, 9]);
        rows.Where(specification.IsSatisfiedBy).Select(r => r.Value).ShouldBe([3, 9]);
    }

    private sealed class Both(ISpecification<Bits> left, ISpecification<Bits> right) : AndSpecification<Bits>(left, right);

    // A user-defined subclass of And is not expanded: each one builds its own expression, so a chain of them recurses
    // through the builder, which continues on a large stack once the caller's runs low.
    [Fact]
    public void Chain_Of_20000_User_Defined_Junctions_Should_Build_Without_Overflowing_The_Stack()
    {
        ISpecification<Bits> specification = Spec.Where<Bits>(b => b.Value != -1);
        for (int i = 0; i < 20_000; i++)
        {
            int k = i;
            specification = new Both(specification, Spec.Where<Bits>(b => b.Value != -k - 2));
        }

        specification.IsSatisfiedBy(new Bits { Value = 1 }).ShouldBeTrue();
        specification.IsSatisfiedBy(new Bits { Value = -500 }).ShouldBeFalse();
    }

    // A run longer than 1,000 is halved; here the second half holds most of the operands, so the first is rebound.
    [Fact]
    public void Long_Run_Whose_Second_Half_Holds_Most_Operands_Should_Keep_Its_Meaning()
    {
        OnLargeStack(() =>
        {
            ISpecification<Bits> heavy = Spec.Where<Bits>(b => b.Value != -1);
            for (int i = 0; i < 3000; i++)
            {
                int k = i;
                heavy = Spec.Where<Bits>(b => b.Value != -k - 2).Or(heavy);
            }

            ISpecification<Bits> run = Spec.Where<Bits>(b => b.Value >= 0);
            for (int i = 0; i < 1000; i++)
            {
                int k = i;
                run = run.And(Spec.Where<Bits>(b => b.Value != 100_000 + k));
            }

            ISpecification<Bits> specification = run.And(heavy).And(Spec.Where<Bits>(b => b.Value < 50));

            Func<Bits, bool> compiled = specification.ToExpression().Compile();
            compiled(new Bits { Value = 7 }).ShouldBeTrue();
            compiled(new Bits { Value = 70 }).ShouldBeFalse();
            compiled(new Bits { Value = -3 }).ShouldBeFalse();
            compiled(new Bits { Value = 100_500 }).ShouldBeFalse();
        });
    }
}
