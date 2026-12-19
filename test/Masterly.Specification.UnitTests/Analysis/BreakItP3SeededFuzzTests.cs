using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 2 (logic-analysis): differential fuzzing. Exploratory.
public class BreakItP3SeededFuzzTests
{
    private static readonly int Seed = int.Parse(Environment.GetEnvironmentVariable("BI_P3_SEED") ?? "7");

    public enum Kind { A, B, C }

    public sealed class X
    {
        public int I { get; init; }
        public int? N { get; init; }
        public double D { get; init; }
        public double? ND { get; init; }
        public float F { get; init; }
        public decimal M { get; init; }
        public string? S { get; init; }
        public bool B { get; init; }
        public bool B2 { get; init; }
        public bool? NB { get; init; }
        public DateTime T { get; init; }
        public DateTime? NT { get; init; }
        public Kind E { get; init; }
        public Kind? NE { get; init; }
        public int[] Arr { get; init; } = [];

        public override string ToString() =>
            $"I={I} N={N?.ToString() ?? "null"} D={D} ND={ND?.ToString() ?? "null"} F={F} M={M} S={S ?? "null"} B={B} B2={B2} NB={NB?.ToString() ?? "null"} T={T:O} NT={NT?.ToString("O") ?? "null"} E={E} NE={NE?.ToString() ?? "null"}";
    }

    private static readonly DateTime Day = new(2024, 1, 1);
    private static readonly int[] Ids = [0, 5];

    private static readonly Expression<Func<X, bool>>[] Leaves =
    [
        x => x.I < 5, x => x.I >= 5, x => x.I <= 5, x => x.I > 5, x => x.I == 5, x => x.I != 5, x => 5 < x.I, x => 5 >= x.I, x => 5 == x.I,
        x => x.N < 5, x => x.N >= 5, x => x.N <= 5, x => x.N > 5, x => x.N == 5, x => x.N != 5, x => x.N == null, x => x.N != null, x => 5 > x.N,
        x => x.D < 5, x => x.D >= 5, x => x.D <= 5, x => x.D > 5, x => x.D == 5, x => x.D != 5, x => x.D == x.D, x => x.D != x.D, x => 5 <= x.D,
        x => x.ND < 5, x => x.ND >= 5, x => x.ND == 5, x => x.ND != 5, x => x.ND == null,
        x => x.F < 5, x => x.F >= 5, x => x.F == 5f, x => x.F != 5f,
        x => x.M < 5, x => x.M >= 5, x => x.M == 5m, x => x.M != 5m, x => x.M <= 5, x => x.M > 5,
        x => x.S == "a", x => x.S != "a", x => x.S == null, x => x.S != null, x => "a" == x.S,
        x => x.B, x => x.B2, x => x.B == true, x => x.B == false, x => x.B != true, x => x.B == x.B2, x => x.B != x.B2, x => true == x.B,
        x => x.NB == true, x => x.NB != true, x => x.NB == false, x => x.NB == null, x => x.NB.HasValue,
        x => x.T < Day, x => x.T >= Day, x => x.T == Day, x => x.T != Day, x => x.T > Day, x => x.T <= Day,
        x => x.NT < Day, x => x.NT >= Day, x => x.NT == Day, x => x.NT != Day, x => x.NT == null,
        x => x.E == Kind.A, x => x.E != Kind.A, x => x.E < Kind.B, x => x.E >= Kind.B,
        x => x.NE == Kind.A, x => x.NE != Kind.A, x => x.NE < Kind.B, x => x.NE >= Kind.B, x => x.NE == null,
        x => true, x => false,
        x => Ids.Contains(x.I), x => !Ids.Contains(x.I), x => x.Arr.Contains(5), x => x.Arr.Length > 1,
        x => x.S!.Length > 0, x => x.N!.Value > 5,
        x => (x.I < 5) & (x.D < 5), x => (x.I < 5) | x.B, x => x.B ^ x.B2,
        x => (x.I < 5 ? x.B : x.B2), x => (x.B ? true : x.I < 5), x => (x.B ? x.I < 5 : true), x => (x.B ? false : x.I < 5), x => (x.B ? x.I < 5 : false),
        x => !(x.D < 5), x => !(x.N < 5), x => !(x.I < 5), x => !(x.NT < Day), x => !(x.M < 5), x => !(x.F >= 5), x => !(x.NE < Kind.B), x => !(x.S == "a"),
        x => (x.B == true) == (x.I < 5), x => (x.B != x.B2) != false, x => (x.I < 5) == false, x => (x.D >= 5) != true,
    ];

    private static readonly X[] Objects = BuildObjects();

    private static X[] BuildObjects()
    {
        Random random = new(12345);
        int?[] ns = [null, 0, 5, 6];
        double[] ds = [double.NaN, 0, 5, 6, -0.0, double.PositiveInfinity, double.NegativeInfinity];
        double?[] nds = [null, double.NaN, 0, 5, 6];
        float[] fs = [float.NaN, 0, 5, 6];
        string?[] ss = [null, "a", "A", "b", ""];
        bool?[] nbs = [null, true, false];
        DateTime[] ts = [Day, Day.AddDays(-1), Day.AddDays(1)];
        DateTime?[] nts = [null, Day, Day.AddDays(-1), Day.AddDays(1)];
        Kind?[] nes = [null, Kind.A, Kind.B, Kind.C];
        int[][] arrs = [[], [5], [1, 5], [1, 2]];

        List<X> list = [];
        for (int i = 0; i < 400; i++)
        {
            list.Add(new X
            {
                I = random.Next(3, 8),
                N = ns[random.Next(ns.Length)],
                D = ds[random.Next(ds.Length)],
                ND = nds[random.Next(nds.Length)],
                F = fs[random.Next(fs.Length)],
                M = random.Next(3, 8),
                S = ss[random.Next(ss.Length)],
                B = random.Next(2) == 0,
                B2 = random.Next(2) == 0,
                NB = nbs[random.Next(nbs.Length)],
                T = ts[random.Next(ts.Length)],
                NT = nts[random.Next(nts.Length)],
                E = (Kind)random.Next(3),
                NE = nes[random.Next(nes.Length)],
                Arr = arrs[random.Next(arrs.Length)],
            });
        }

        return [.. list];
    }

    private sealed class Rebinder(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }

    private static Expression Body(Expression<Func<X, bool>> lambda, ParameterExpression p) =>
        new Rebinder(lambda.Parameters[0], p).Visit(lambda.Body);

    private static Expression RandomBody(Random random, ParameterExpression p, int depth, int leafPool)
    {
        if (depth == 0 || random.Next(5) == 0)
            return Body(Leaves[PickLeaf(random, leafPool)], p);

        switch (random.Next(10))
        {
            case 0: case 1: case 2:
                return Expression.AndAlso(RandomBody(random, p, depth - 1, leafPool), RandomBody(random, p, depth - 1, leafPool));
            case 3: case 4: case 5:
                return Expression.OrElse(RandomBody(random, p, depth - 1, leafPool), RandomBody(random, p, depth - 1, leafPool));
            case 6: case 7:
                return Expression.Not(RandomBody(random, p, depth - 1, leafPool));
            case 8:
                return Expression.Condition(RandomBody(random, p, depth - 1, leafPool), RandomBody(random, p, depth - 1, leafPool), RandomBody(random, p, depth - 1, leafPool));
            default:
                return random.Next(2) == 0
                    ? Expression.Equal(RandomBody(random, p, depth - 1, leafPool), RandomBody(random, p, depth - 1, leafPool))
                    : Expression.NotEqual(RandomBody(random, p, depth - 1, leafPool), RandomBody(random, p, depth - 1, leafPool));
        }
    }

    // A small window of leaves per expression, so duplicates and complements actually meet.
    private static int PickLeaf(Random random, int leafPool)
    {
        return (leafPool + random.Next(6)) % Leaves.Length;
    }

    private static Expression<Func<X, bool>> RandomLambda(Random random, int depth)
    {
        ParameterExpression p = Expression.Parameter(typeof(X), "x");
        int pool = random.Next(Leaves.Length);
        return Expression.Lambda<Func<X, bool>>(RandomBody(random, p, depth, pool), p);
    }

    private static bool? Run(Func<X, bool> predicate, X obj)
    {
        try
        {
            return predicate(obj);
        }
        catch (Exception)
        {
            return null;
        }
    }

    [Fact]
    public void Fuzz_Simplify_Should_Keep_The_Meaning()
    {
        Random random = new(Seed * 100 + 1);
        List<string> failures = [];

        for (int round = 0; round < 6000 && failures.Count < 8; round++)
        {
            Expression<Func<X, bool>> lambda = RandomLambda(random, 4);
            ISpecification<X> original = new RawSpec(lambda);
            Func<X, bool> compiled = lambda.Compile();

            ISpecification<X> simplified;
            Func<X, bool> simplifiedCompiled;
            try
            {
                simplified = original.Simplify();
                simplifiedCompiled = simplified.ToExpression().Compile();
            }
            catch (Exception exception)
            {
                failures.Add($"Simplify threw {exception.GetType().Name}: {exception.Message}\n  {lambda}");
                continue;
            }

            foreach (X obj in Objects)
            {
                bool? expected = Run(compiled, obj);
                if (expected is null)
                    continue;

                bool? actual = Run(simplifiedCompiled, obj);
                if (actual != expected)
                {
                    failures.Add($"original {expected}, simplified {(actual?.ToString() ?? "threw")}\n  {lambda}\n  => {simplified.ToExpression()}\n  obj: {obj}");
                    break;
                }
            }
        }

        failures.ShouldBeEmpty(string.Join("\n\n", failures));
    }

    [Fact]
    public void Fuzz_Trace_And_Evaluate_Should_Agree_With_IsSatisfiedBy()
    {
        Random random = new(Seed * 100 + 2);
        List<string> failures = [];

        for (int round = 0; round < 3000 && failures.Count < 8; round++)
        {
            Expression<Func<X, bool>> lambda = RandomLambda(random, 3);
            ISpecification<X> spec = new RawSpec(lambda);
            Func<X, bool> compiled = lambda.Compile();

            foreach (X obj in Objects.Take(60))
            {
                bool? expected = Run(compiled, obj);
                if (expected is null)
                    continue;

                bool trace = spec.Trace(obj).IsSatisfied;
                if (trace != expected)
                {
                    failures.Add($"IsSatisfiedBy {expected}, Trace {trace}\n  {lambda}\n  obj: {obj}\n{spec.Trace(obj)}");
                    break;
                }

                bool? evaluate;
                try
                {
                    evaluate = spec.Evaluate(obj).IsSatisfied;
                }
                catch (Exception)
                {
                    evaluate = null;
                }

                if (evaluate != expected)
                {
                    failures.Add($"IsSatisfiedBy {expected}, Evaluate {(evaluate?.ToString() ?? "threw")}\n  {lambda}\n  obj: {obj}");
                    break;
                }
            }
        }

        failures.ShouldBeEmpty(string.Join("\n\n", failures));
    }

    [Fact]
    public void Fuzz_Logic_Proofs_Should_Have_No_Counter_Example()
    {
        Random random = new(Seed * 100 + 3);
        List<string> failures = [];
        int proofs = 0;

        for (int round = 0; round < 20000 && failures.Count < 8; round++)
        {
            // Both sides draw from the same leaf window so that proofs actually happen.
            ParameterExpression p = Expression.Parameter(typeof(X), "x");
            ParameterExpression q = Expression.Parameter(typeof(X), "y");
            int pool = random.Next(Leaves.Length);
            Expression<Func<X, bool>> left = Expression.Lambda<Func<X, bool>>(RandomBody(random, p, 2, pool), p);
            Expression<Func<X, bool>> right = Expression.Lambda<Func<X, bool>>(RandomBody(random, q, 2, pool), q);
            ISpecification<X> a = new RawSpec(left);
            ISpecification<X> b = new RawSpec(right);

            bool equivalent, entails, exclusive;
            try
            {
                equivalent = a.IsEquivalentTo(b);
                entails = a.Entails(b);
                exclusive = a.IsMutuallyExclusiveWith(b);
            }
            catch (Exception exception)
            {
                failures.Add($"threw {exception.GetType().Name}: {exception.Message}\n  {left}\n  {right}");
                continue;
            }

            if (!equivalent && !entails && !exclusive)
                continue;

            proofs++;
            Func<X, bool> ca = left.Compile();
            Func<X, bool> cb = right.Compile();

            foreach (X obj in Objects)
            {
                bool? ra = Run(ca, obj);
                bool? rb = Run(cb, obj);
                if (ra is null || rb is null)
                    continue;

                if (equivalent && ra != rb)
                {
                    failures.Add($"IsEquivalentTo said yes: left {ra}, right {rb}\n  {left}\n  {right}\n  obj: {obj}");
                    break;
                }

                if (entails && ra == true && rb == false)
                {
                    failures.Add($"Entails said yes: left {ra}, right {rb}\n  {left}\n  {right}\n  obj: {obj}");
                    break;
                }

                if (exclusive && ra == true && rb == true)
                {
                    failures.Add($"IsMutuallyExclusiveWith said yes: both true\n  {left}\n  {right}\n  obj: {obj}");
                    break;
                }
            }
        }

        proofs.ShouldBeGreaterThan(100);
        failures.ShouldBeEmpty(string.Join("\n\n", failures));
    }

    [Fact]
    public void Fuzz_Analyze_Tautology_And_Contradiction_Should_Hold()
    {
        Random random = new(Seed * 100 + 4);
        List<string> failures = [];
        int verdicts = 0;

        for (int round = 0; round < 20000 && failures.Count < 8; round++)
        {
            Expression<Func<X, bool>> lambda = RandomLambda(random, 3);
            ISpecification<X> spec = new RawSpec(lambda);
            SpecificationAnalysis analysis;
            try
            {
                analysis = spec.Analyze();
            }
            catch (NotSupportedException)
            {
                continue;
            }

            if (analysis.IsContingent)
                continue;

            verdicts++;
            Func<X, bool> compiled = lambda.Compile();
            foreach (X obj in Objects)
            {
                bool? result = Run(compiled, obj);
                if (result is null)
                    continue;

                if (result != analysis.IsTautology)
                {
                    failures.Add($"Analyze said {(analysis.IsTautology ? "tautology" : "contradiction")} but result is {result}\n  {lambda}\n  obj: {obj}");
                    break;
                }
            }
        }

        verdicts.ShouldBeGreaterThan(50);
        failures.ShouldBeEmpty(string.Join("\n\n", failures));
    }

    [Fact]
    public void Fuzz_Equal_Specifications_Should_Hash_Alike_And_Mean_The_Same()
    {
        Random random = new(Seed * 100 + 5);
        List<string> failures = [];
        SpecificationEqualityComparer<X> comparer = SpecificationEqualityComparer<X>.Instance;
        int equalPairs = 0;

        for (int round = 0; round < 40000 && failures.Count < 8; round++)
        {
            ParameterExpression p = Expression.Parameter(typeof(X), "x");
            ParameterExpression q = Expression.Parameter(typeof(X), "y");
            int pool = random.Next(Leaves.Length);
            Expression<Func<X, bool>> left = Expression.Lambda<Func<X, bool>>(RandomBody(random, p, 1, pool), p);
            Expression<Func<X, bool>> right = Expression.Lambda<Func<X, bool>>(RandomBody(random, q, 1, pool), q);
            ISpecification<X> a = new RawSpec(left);
            ISpecification<X> b = new RawSpec(right);

            if (!comparer.Equals(a, b))
                continue;

            equalPairs++;
            if (comparer.GetHashCode(a) != comparer.GetHashCode(b))
                failures.Add($"equal but hashes differ\n  {left}\n  {right}");

            Func<X, bool> ca = left.Compile();
            Func<X, bool> cb = right.Compile();
            foreach (X obj in Objects)
            {
                bool? ra = Run(ca, obj);
                bool? rb = Run(cb, obj);
                if (ra != rb)
                {
                    failures.Add($"equal but differ: {ra} vs {rb}\n  {left}\n  {right}\n  obj: {obj}");
                    break;
                }
            }
        }

        equalPairs.ShouldBeGreaterThan(50);
        failures.ShouldBeEmpty(string.Join("\n\n", failures));
    }

    private sealed class RawSpec(Expression<Func<X, bool>> expression) : Specification<X>
    {
        public override Expression<Func<X, bool>> ToExpression() => expression;
    }
}
