using System.Linq.Expressions;
using System.Text;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 4, area what-if-p3-fixes: the engine against brute force over four int members.
// A miss is "not achievable" with IsExhaustive true while a change of at most MaxChanges members in [-3, 26] works.
public class BreakItP4FuzzTests
{
    public sealed class Quad
    {
        public int A { get; set; }
        public int B { get; set; }
        public int C { get; set; }
        public int D { get; set; }

        public override string ToString() => $"A={A},B={B},C={C},D={D}";
    }

    private static readonly string[] Names = ["A", "B", "C", "D"];

    [Theory]
    [InlineData(1, 3, false)]
    [InlineData(2, 3, true)]
    [InlineData(3, 2, false)]
    [InlineData(4, 4, false)]
    public void Fuzz(int seed, int maxChanges, bool withOr)
    {
        Random random = new(seed);
        StringBuilder log = new();
        int failures = 0, wrong = 0, cases = 0;
        const int Low = -3, High = 26;

        for (int n = 0; n < 400 && failures < 12; n++)
        {
            ParameterExpression x = Expression.Parameter(typeof(Quad), "x");
            Expression Atom()
            {
                Expression left = Expression.Property(x, Names[random.Next(4)]);
                Expression right;
                if (random.Next(3) == 0)
                {
                    right = Expression.Constant(random.Next(0, 21));
                }
                else
                {
                    string other;
                    do other = Names[random.Next(4)]; while (other == ((MemberExpression)left).Member.Name);
                    right = Expression.Property(x, other);
                }

                return random.Next(6) switch
                {
                    0 => Expression.LessThan(left, right),
                    1 => Expression.LessThanOrEqual(left, right),
                    2 => Expression.GreaterThan(left, right),
                    3 => Expression.GreaterThanOrEqual(left, right),
                    4 => Expression.Equal(left, right),
                    _ => Expression.NotEqual(left, right),
                };
            }

            Expression body = Atom();
            int atoms = random.Next(2, 6);
            for (int i = 1; i < atoms; i++)
                body = withOr && random.Next(4) == 0 ? Expression.OrElse(body, Atom()) : Expression.AndAlso(body, Atom());

            Expression<Func<Quad, bool>> lambda = Expression.Lambda<Func<Quad, bool>>(body, x);
            Func<Quad, bool> compiled = lambda.Compile();
            ISpecification<Quad> rule = Spec.Where(lambda);

            Quad start = new() { A = random.Next(0, 21), B = random.Next(0, 21), C = random.Next(0, 21), D = random.Next(0, 21) };
            if (compiled(start))
                continue;

            cases++;
            CounterfactualResult result = rule.HowToSatisfy(new Quad { A = start.A, B = start.B, C = start.C, D = start.D }, o => o.MaxChanges = maxChanges);

            foreach (Counterfactual alternative in result.Alternatives)
            {
                Quad copy = new() { A = start.A, B = start.B, C = start.C, D = start.D };
                foreach (MemberChange change in alternative.Changes)
                    typeof(Quad).GetProperty(change.Member)!.SetValue(copy, change.To);
                if (!compiled(copy))
                {
                    wrong++;
                    log.AppendLine($"WRONG {lambda.Body} from {start}: {alternative}");
                }
            }

            if (result.IsAchievable || !result.IsExhaustive)
                continue;

            // Brute force: any assignment in the domain within maxChanges changes.
            Quad probe = new();
            string? witness = null;
            for (int a = Low; a <= High && witness is null; a++)
                for (int b = Low; b <= High && witness is null; b++)
                    for (int c = Low; c <= High && witness is null; c++)
                        for (int d = Low; d <= High && witness is null; d++)
                        {
                            int changes = (a != start.A ? 1 : 0) + (b != start.B ? 1 : 0) + (c != start.C ? 1 : 0) + (d != start.D ? 1 : 0);
                            if (changes > maxChanges)
                                continue;
                            probe.A = a; probe.B = b; probe.C = c; probe.D = d;
                            if (compiled(probe))
                                witness = probe.ToString();
                        }

            if (witness is not null)
            {
                failures++;
                log.AppendLine($"MISSED {lambda.Body} from {start} (max {maxChanges}): e.g. {witness}");
            }
        }

        wrong.ShouldBe(0, log.ToString());
        failures.ShouldBe(0, $"cases={cases}: {log}");
    }
}
