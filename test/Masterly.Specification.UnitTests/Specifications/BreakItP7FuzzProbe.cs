using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class BreakItP7FuzzProbe(ITestOutputHelper output)
{
    public sealed class Bits
    {
        public int Value { get; set; }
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

    private static Node Random(Random random, int depth, int variables, bool leftSpine)
    {
        if (depth == 0 || random.Next(6) == 0)
            return new L(random.Next(variables));

        int pick = random.Next(12);
        if (pick == 0) return new U("Not", Random(random, depth - 1, variables, leftSpine));
        if (pick == 1) return new U("Named", Random(random, depth - 1, variables, leftSpine));
        string op = Binary[random.Next(Binary.Length)];
        return new B(op, Random(random, depth - 1, variables, leftSpine), Random(random, leftSpine ? Math.Min(depth - 1, 1) : depth - 1, variables, leftSpine));
    }

    private static ISpecification<Bits> Build(Node node, List<int> built) => node switch
    {
        L leaf => new Leaf(leaf.Index, built),
        U { Op: "Not" } u => Build(u.Inner, built).Not(),
        U u => Build(u.Inner, built).Named("n"),
        B b => b.Op switch
        {
            "And" => Build(b.Left, built).And(Build(b.Right, built)),
            "Or" => Build(b.Left, built).Or(Build(b.Right, built)),
            "AndNot" => Build(b.Left, built).AndNot(Build(b.Right, built)),
            "Xor" => Build(b.Left, built).Xor(Build(b.Right, built)),
            "Implies" => Build(b.Left, built).Implies(Build(b.Right, built)),
            "Iff" => Build(b.Left, built).Iff(Build(b.Right, built)),
            "Nand" => Build(b.Left, built).Nand(Build(b.Right, built)),
            _ => Build(b.Left, built).Nor(Build(b.Right, built)),
        },
        _ => throw new InvalidOperationException()
    };

    // The order the recursive operators called ToExpression(): left then right, right first for AndNot.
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

    [Theory]
    [InlineData(false, 9)]
    [InlineData(true, 40)]
    [InlineData(true, 1500)]
    public void Random_Trees_Keep_Meaning_Build_Order_And_Evaluation_Order(bool leftSpine, int depth)
    {
        const int Variables = 6;
        Random random = new(12345 + depth);
        int trees = depth > 100 ? 15 : 300;
        int checkedOrder = 0;
        for (int t = 0; t < trees; t++)
        {
            Node tree = Random(random, depth, Variables, leftSpine);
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
                {
                    _evaluated.ShouldBe(reference, $"evaluation order of tree {t}, value {value}");
                    checkedOrder++;
                }

                _evaluated = null;
            }

            specification.IsSatisfiedBy(new Bits { Value = t % (1 << Variables) }).ShouldBe(Truth(tree, t % (1 << Variables), null));
        }

        output.WriteLine($"order checks: {checkedOrder}");
    }

    // A run of And / Or longer than 1,000, with other operators as operands.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Long_Runs_Keep_Meaning_Build_Order_And_Evaluation_Order(bool and)
    {
        // The test's own helpers recurse over the model tree, so they get a large stack.
        Exception? failure = null;
        Thread thread = new(() =>
        {
            try { LongRuns(and); }
            catch (Exception exception) { failure = exception; }
        }, 512 * 1024 * 1024);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw new Exception(failure.ToString());
    }

    private static void LongRuns(bool and)
    {
        const int Variables = 6;
        Random random = new(777);
        for (int t = 0; t < 6; t++)
        {
            int length = 1001 + random.Next(3000);
            Node tree = Random(random, 3, Variables, false);
            for (int i = 1; i < length; i++)
            {
                Node operand = random.Next(10) == 0 ? Random(random, 3, Variables, false) : new L(random.Next(Variables));
                // Mostly constant-true (for And) operands so that evaluation goes far into the run.
                if (random.Next(8) != 0)
                    operand = and ? new B("Or", operand, new U("Not", operand)) : new B("And", operand, new U("Not", operand));
                tree = new B(and ? "And" : "Or", tree, operand);
            }

            List<int> built = [];
            ISpecification<Bits> specification = Build(tree, built);
            built.Clear();
            Expression<Func<Bits, bool>> expression = specification.ToExpression();
            List<int> expected = [];
            ExpectedBuildOrder(tree, expected);
            built.ShouldBe(expected);

            Func<Bits, bool> compiled = expression.Compile();
            bool orderComparable = !HasXorOrIff(tree);
            for (int value = 0; value < 1 << Variables; value++)
            {
                List<int> reference = [];
                bool truth = Truth(tree, value, reference);
                _evaluated = [];
                compiled(new Bits { Value = value }).ShouldBe(truth);
                if (orderComparable)
                    _evaluated.ShouldBe(reference);
                _evaluated = null;
            }
        }
    }
}
