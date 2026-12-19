using System.Linq.Expressions;
using System.Text;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 6: random systems of scorecards whose thresholds feed each other; memory against expression.</summary>
public class BreakItP6ScorecardFuzzTests(ITestOutputHelper output)
{
    private sealed class Item
    {
        public bool A { get; set; }
        public bool B { get; set; }
        public bool C { get; set; }
    }

    private static readonly Expression<Func<Item, bool>>[] Bases = [x => x.A, x => x.B, x => x.C, x => !x.A, x => true];
    private static readonly string[] BaseNames = ["A", "B", "C", "!A", "true"];

    private int Run(int seed, string[] forms, bool negativeWeights, StringBuilder log)
    {
        Random random = new(seed);
        int cardCount = random.Next(1, 4);
        Scorecard<Item>[] cards = Enumerable.Range(0, cardCount).Select(_ => Scorecard.For<Item>()).ToArray();
        StringBuilder description = new();
        List<(ISpecification<Item> Spec, string Name)> thresholds = [];

        for (int c = 0; c < cardCount; c++)
        {
            int count = random.Next(1, 3);
            for (int i = 0; i < count; i++)
            {
                int b = random.Next(Bases.Length);
                double weight = negativeWeights && random.Next(5) == 0 ? -random.Next(1, 4) : random.Next(1, 4);
                cards[c].Add(Bases[b], weight, BaseNames[b]);
                description.AppendLine($"card{c}.Add({BaseNames[b]}, {weight})");
            }
        }

        int thresholdCount = random.Next(2, 5);
        for (int t = 0; t < thresholdCount; t++)
        {
            int c = random.Next(cardCount);
            double at = random.Next(1, 7);
            thresholds.Add((cards[c].AtLeast(at), $"t{t}"));
            description.AppendLine($"t{t} = card{c}.AtLeast({at})");
        }

        int links = random.Next(1, 5);
        for (int l = 0; l < links; l++)
        {
            int c = random.Next(cardCount);
            (ISpecification<Item> threshold, string name) = thresholds[random.Next(thresholds.Count)];
            int b = random.Next(3);
            ISpecification<Item> flag = Spec.Where(Bases[b]);
            string form = forms[random.Next(forms.Length)];
            double weight = negativeWeights && random.Next(5) == 0 ? -random.Next(1, 4) : random.Next(1, 4);
            ISpecification<Item> criterion = form switch
            {
                "direct" => threshold,
                "named" => threshold.Named("n"),
                "not" => threshold.Not(),
                "and" => threshold.And(flag),
                "flagAnd" => flag.And(threshold),
                "or" => threshold.Or(flag),
                "flagOr" => flag.Or(threshold),
                "lambda" => Spec.Where<Item>(x => threshold.IsSatisfiedBy(x)),
                "lambdaOr" => Spec.Where<Item>(x => x.A || threshold.IsSatisfiedBy(x)),
                _ => throw new InvalidOperationException(form),
            };
            cards[c].Add(criterion, weight, form);
            description.AppendLine($"card{c}.Add({form}({name}{(form is "and" or "flagAnd" or "or" or "flagOr" ? ", " + BaseNames[b] : "")}), {weight})");
        }

        int disagreements = 0;
        foreach ((ISpecification<Item> threshold, string name) in thresholds)
        {
            Func<Item, bool> compiled = threshold.ToExpression().Compile();
            for (int bits = 0; bits < 8; bits++)
            {
                Item item = new() { A = (bits & 1) != 0, B = (bits & 2) != 0, C = (bits & 4) != 0 };
                bool inMemory = threshold.IsSatisfiedBy(item);
                bool again = threshold.IsSatisfiedBy(item);
                bool byExpression = compiled(item);
                if (inMemory != byExpression || inMemory != again)
                {
                    if (disagreements == 0)
                        log.AppendLine($"--- seed {seed}\n{description}");
                    log.AppendLine($"  {name} on A={item.A} B={item.B} C={item.C}: IsSatisfiedBy {inMemory} (again {again}), expression {byExpression}");
                    disagreements++;
                }
            }
        }

        return disagreements;
    }

    [Theory]
    [InlineData("direct,named", false)]
    [InlineData("direct,named", true)]
    [InlineData("direct,named,lambda", false)]
    [InlineData("direct,named,lambda", true)]
    [InlineData("direct,lambdaOr", false)]
    [InlineData("direct,not", false)]
    [InlineData("direct,and,flagAnd", false)]
    [InlineData("direct,or,flagOr", false)]
    public void Memory_And_Expression_Should_Agree(string forms, bool negativeWeights)
    {
        StringBuilder log = new();
        int failingSeeds = 0;
        for (int seed = 0; seed < 3000; seed++)
        {
            StringBuilder one = new();
            if (Run(seed, forms.Split(','), negativeWeights, one) > 0)
            {
                failingSeeds++;
                if (failingSeeds <= 3)
                    log.Append(one);
            }
        }

        output.WriteLine($"forms {forms}, negative weights {negativeWeights}: {failingSeeds} of 3000 systems disagree");
        output.WriteLine(log.ToString());
        failingSeeds.ShouldBe(0);
    }
}
