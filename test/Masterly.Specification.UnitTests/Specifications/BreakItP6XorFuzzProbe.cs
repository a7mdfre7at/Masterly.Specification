using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 6, area logic-p5-fixes: differential check of Xor around the 256-node switch. Random trees
/// over six one-bit conditions, with operands padded past the limit, against a reference evaluation, through
/// IsSatisfiedBy, the queryable path, Trace, Evaluate and Simplify. Expected to pass.
/// </summary>
public class BreakItP6XorFuzzProbe
{
    private sealed class Bits
    {
        public int Value { get; set; }
    }

    private static (ISpecification<Bits> Spec, Func<int, bool> Reference) Build(Random random, int depth)
    {
        if (depth == 0 || random.Next(6) == 0)
        {
            int bit = random.Next(6);
            return (Spec.Where<Bits>(b => (b.Value & (1 << bit)) != 0), v => (v & (1 << bit)) != 0);
        }

        (ISpecification<Bits> left, Func<int, bool> leftRef) = Build(random, depth - 1);
        (ISpecification<Bits> right, Func<int, bool> rightRef) = Build(random, depth - 1);

        switch (random.Next(7))
        {
            case 0: return (left.And(right), v => leftRef(v) && rightRef(v));
            case 1: return (left.Or(right), v => leftRef(v) || rightRef(v));
            case 2: return (left.Not(), v => !leftRef(v));
            case 3:
            {
                // Pad one side past 256 nodes without changing its meaning.
                ISpecification<Bits> padded = left;
                int pads = random.Next(0, 60);
                for (int i = 0; i < pads; i++)
                    padded = padded.And(left);

                return random.Next(2) == 0
                    ? (padded.Xor(right), v => leftRef(v) ^ rightRef(v))
                    : (right.Xor(padded), v => leftRef(v) ^ rightRef(v));
            }
            default: return (left.Xor(right), v => leftRef(v) ^ rightRef(v));
        }
    }

    [Fact]
    public void Xor_Should_Agree_With_A_Reference_Evaluation_On_Every_Path()
    {
        Random random = new(20261208);
        List<Bits> all = Enumerable.Range(0, 64).Select(v => new Bits { Value = v }).ToList();

        for (int round = 0; round < 80; round++)
        {
            (ISpecification<Bits> spec, Func<int, bool> reference) = Build(random, 4);
            List<int> expected = all.Where(b => reference(b.Value)).Select(b => b.Value).ToList();

            all.Where(spec.IsSatisfiedBy).Select(b => b.Value).ToList().ShouldBe(expected, "IsSatisfiedBy, round " + round);
            all.AsQueryable().Where(spec.ToExpression()).Select(b => b.Value).ToList().ShouldBe(expected, "queryable, round " + round);
            all.Where(b => spec.Trace(b).IsSatisfied).Select(b => b.Value).ToList().ShouldBe(expected, "Trace, round " + round);

            if (round % 10 == 0)
            {
                all.Where(b => spec.Evaluate(b).IsSatisfied).Select(b => b.Value).ToList().ShouldBe(expected, "Evaluate, round " + round);
                ISpecification<Bits> simplified = spec.Simplify();
                all.Where(simplified.IsSatisfiedBy).Select(b => b.Value).ToList().ShouldBe(expected, "Simplify, round " + round);
            }
        }
    }
}
