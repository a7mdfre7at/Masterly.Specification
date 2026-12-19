using System.Text;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 6: referral bonuses (the threshold asked about another object) next to bonus tiers; memory against expression.</summary>
public class BreakItP6ScorecardReferralFuzzTests(ITestOutputHelper output)
{
    private sealed class Person
    {
        public string Name { get; set; } = "";
        public bool A { get; set; }
        public bool B { get; set; }
        public Person? Referrer { get; set; }
    }

    private static int Run(int seed, bool tiers, bool cycles, StringBuilder log)
    {
        Random random = new(seed);
        StringBuilder description = new();
        Scorecard<Person> card = Scorecard.For<Person>();
        int wa = random.Next(1, 4), wb = random.Next(1, 4);
        card.Add(p => p.A, wa, "A").Add(p => p.B, wb, "B");
        description.AppendLine($"card.Add(A, {wa}).Add(B, {wb})");

        List<(ISpecification<Person> Spec, string Name)> thresholds = [];
        int thresholdCount = random.Next(1, 4);
        for (int t = 0; t < thresholdCount; t++)
        {
            double at = random.Next(1, 8);
            thresholds.Add((card.AtLeast(at), $"t{t}"));
            description.AppendLine($"t{t} = card.AtLeast({at})");
        }

        int links = random.Next(1, 4);
        for (int l = 0; l < links; l++)
        {
            (ISpecification<Person> threshold, string name) = thresholds[random.Next(thresholds.Count)];
            int weight = random.Next(1, 4);
            if (tiers && random.Next(2) == 0)
            {
                card.Add(threshold, weight, "tier");
                description.AppendLine($"card.Add({name}, {weight})");
            }
            else
            {
                card.Add(p => p.Referrer != null && threshold.IsSatisfiedBy(p.Referrer), weight, "referred");
                description.AppendLine($"card.Add(p => p.Referrer != null && {name}.IsSatisfiedBy(p.Referrer), {weight})");
            }
        }

        int count = random.Next(2, 4);
        Person[] people = Enumerable.Range(0, count).Select(i => new Person { Name = "p" + i, A = random.Next(2) == 0, B = random.Next(2) == 0 }).ToArray();
        for (int i = 0; i < count; i++)
        {
            int to = cycles ? random.Next(-1, count) : random.Next(-1, i);
            if (to >= 0 && to != i)
                people[i].Referrer = people[to];
            description.AppendLine($"{people[i].Name}: A={people[i].A} B={people[i].B} referrer={people[i].Referrer?.Name ?? "-"}");
        }

        int disagreements = 0;
        foreach ((ISpecification<Person> threshold, string name) in thresholds)
        {
            Func<Person, bool> compiled = threshold.ToExpression().Compile();
            foreach (Person person in people)
            {
                bool inMemory = threshold.IsSatisfiedBy(person);
                bool byExpression = compiled(person);
                if (inMemory != byExpression)
                {
                    if (disagreements == 0)
                        log.AppendLine($"--- seed {seed}\n{description}");
                    log.AppendLine($"  {name} on {person.Name}: IsSatisfiedBy {inMemory}, expression {byExpression}");
                    disagreements++;
                }
            }
        }

        return disagreements;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Memory_And_Expression_Should_Agree(bool tiers, bool cycles)
    {
        StringBuilder log = new();
        int failingSeeds = 0;
        for (int seed = 0; seed < 4000; seed++)
        {
            StringBuilder one = new();
            if (Run(seed, tiers, cycles, one) > 0)
            {
                failingSeeds++;
                if (failingSeeds <= 3)
                    log.Append(one);
            }
        }

        output.WriteLine($"tiers {tiers}, cycles {cycles}: {failingSeeds} of 4000 systems disagree");
        output.WriteLine(log.ToString());
        failingSeeds.ShouldBe(0);
    }
}
