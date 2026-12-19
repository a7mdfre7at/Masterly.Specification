using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class InstrumentationTests
{
    private record Item(string Name, decimal Price);

    private class ExpensiveSpecification : Specification<Item>
    {
        public override Expression<Func<Item, bool>> ToExpression() => i => i.Price > 50m;
    }

    private static readonly Item[] Items =
    [
        new("Cheap", 10m), new("Pricey", 90m), new("Mid", 50m), new("Luxury", 500m)
    ];

    [Fact]
    public void Instrumented_Should_Count_Evaluations_And_Outcomes()
    {
        InstrumentedSpecification<Item> spec = new ExpensiveSpecification().Instrumented();

        foreach (Item item in Items)
            spec.IsSatisfiedBy(item);

        spec.Statistics.Evaluations.ShouldBe(4);
        spec.Statistics.Satisfied.ShouldBe(2);
        spec.Statistics.Unsatisfied.ShouldBe(2);
        spec.Statistics.SatisfactionRate.ShouldBe(0.5);
        spec.Statistics.TotalTime.ShouldBeGreaterThan(TimeSpan.Zero);
        spec.Statistics.AverageTime.ShouldBeLessThanOrEqualTo(spec.Statistics.TotalTime);
    }

    [Fact]
    public void Instrumented_Should_Not_Change_The_Outcome_Or_The_Expression()
    {
        ExpensiveSpecification original = new();
        InstrumentedSpecification<Item> spec = original.Instrumented();

        foreach (Item item in Items)
            spec.IsSatisfiedBy(item).ShouldBe(original.IsSatisfiedBy(item));

        Items.AsQueryable().Where(spec.ToExpression()).Select(i => i.Name).ShouldBe(["Pricey", "Luxury"]);
    }

    [Fact]
    public void Instrumented_Should_Invoke_The_Callback_For_Each_Evaluation()
    {
        List<(string Name, bool Satisfied)> seen = [];
        InstrumentedSpecification<Item> spec = new ExpensiveSpecification()
            .Instrumented((item, satisfied, _) => seen.Add((item.Name, satisfied)));

        spec.IsSatisfiedBy(Items[0]);
        spec.IsSatisfiedBy(Items[1]);

        seen.ShouldBe([("Cheap", false), ("Pricey", true)]);
    }

    [Fact]
    public void Instrumented_Should_Count_In_Memory_Linq_Operators()
    {
        InstrumentedSpecification<Item> spec = new ExpensiveSpecification().Instrumented();

        Items.ToList().Where(spec).Count().ShouldBe(2);

        spec.Statistics.Evaluations.ShouldBe(4);
    }

    [Fact]
    public void Instrumented_Should_Record_Failures_Separately()
    {
        InstrumentedSpecification<Item> spec = Spec.Where<Item>(i => i.Name.Length > 3).Instrumented();

        Should.Throw<NullReferenceException>(() => spec.IsSatisfiedBy(new Item(null!, 1m)));
        spec.IsSatisfiedBy(Items[0]);

        spec.Statistics.Failures.ShouldBe(1);
        spec.Statistics.Evaluations.ShouldBe(1);
    }

    [Fact]
    public void Statistics_Should_Start_Empty_And_Reset()
    {
        InstrumentedSpecification<Item> spec = new ExpensiveSpecification().Instrumented();

        spec.Statistics.SatisfactionRate.ShouldBe(0);
        spec.Statistics.AverageTime.ShouldBe(TimeSpan.Zero);

        spec.IsSatisfiedBy(Items[1]);
        spec.Statistics.Reset();

        spec.Statistics.Evaluations.ShouldBe(0);
        spec.Statistics.Satisfied.ShouldBe(0);
        spec.Statistics.TotalTime.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void Statistics_Should_Stay_Consistent_Under_Concurrent_Use()
    {
        InstrumentedSpecification<Item> spec = new ExpensiveSpecification().Instrumented();

        Parallel.For(0, 4000, i => spec.IsSatisfiedBy(Items[i % Items.Length]));

        spec.Statistics.Evaluations.ShouldBe(4000);
        spec.Statistics.Satisfied.ShouldBe(2000);
    }

    [Fact]
    public void Builder_Should_Accept_Class_Typed_Specifications()
    {
        // These calls bind to the Specification<T> overloads; without them they would be ambiguous.
        ISpecification<Item> spec = Spec.For<Item>()
            .Where(i => i.Name != "Mid")
            .And(new ExpensiveSpecification())
            .Or(new ExpressionSpecification<Item>(i => i.Name == "Cheap"))
            .AndNot(new ExpressionSpecification<Item>(i => i.Price > 400m))
            .Xor(new ExpressionSpecification<Item>(i => i.Name == "Mid"))
            .Build();

        Items.AsQueryable().Where(spec.ToExpression()).Select(i => i.Name).ShouldBe(["Cheap", "Pricey", "Mid"]);
    }
}
