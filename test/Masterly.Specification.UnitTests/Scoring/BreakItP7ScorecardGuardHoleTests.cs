using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it pass 7, scorecard-memoize: criteria the guard should cover or should leave alone.</summary>
public class BreakItP7ScorecardGuardHoleTests(ITestOutputHelper output)
{
    // ---- P1: an interface property whose implementation T inherits from a base class ----

    private interface IHasAge
    {
        int Age { get; }
    }

    private class PersonBase : IHasAge
    {
        public int Age { get; set; }
    }

    private sealed class Employee : PersonBase
    {
        public bool Certified { get; set; }
    }

    private static Expression<Func<T, bool>> Adult<T>() where T : IHasAge
    {
        return x => x.Age >= 18;
    }

    [Fact]
    public void P1_Score_Expression_Over_An_Interface_Property_Implemented_By_A_Base_Class_Should_Build()
    {
        Scorecard<Employee> scorecard = Scorecard.For<Employee>()
            .Add(Adult<Employee>(), 10, "Adult")
            .Add(e => e.Certified, 5, "Certified");
        Employee employee = new() { Age = 30, Certified = true };
        output.WriteLine(Adult<Employee>().ToString());

        scorecard.Score(employee).ShouldBe(15);

        Expression<Func<Employee, double>> expression = scorecard.ToExpression();
        expression.Compile()(employee).ShouldBe(15);
    }

    [Fact]
    public void P1_Threshold_Over_An_Interface_Property_Implemented_By_A_Base_Class_Should_Build_Unguarded()
    {
        Scorecard<Employee> scorecard = Scorecard.For<Employee>()
            .Add(Adult<Employee>(), 10, "Adult")
            .Add(e => e.Certified, 5, "Certified");
        ISpecification<Employee> qualified = scorecard.AtLeast(15);
        Employee employee = new() { Age = 30, Certified = true };

        qualified.IsSatisfiedBy(employee).ShouldBeTrue();

        string text = qualified.ToExpression().ToString();
        output.WriteLine(text);
        text.ShouldNotContain("Ask");
        new[] { employee }.AsQueryable().Any(qualified.ToExpression()).ShouldBeTrue();
    }

    // In memory too, as soon as the threshold is combined: And / Not evaluate through the expression.
    [Fact]
    public void P1_Composite_Of_A_Threshold_Over_An_Interface_Property_Implemented_By_A_Base_Class_Should_Evaluate_In_Memory()
    {
        Scorecard<Employee> scorecard = Scorecard.For<Employee>()
            .Add(Adult<Employee>(), 10, "Adult")
            .Add(e => e.Certified, 5, "Certified");
        Employee employee = new() { Age = 30, Certified = true };

        scorecard.AtLeast(15).IsSatisfiedBy(employee).ShouldBeTrue();
        scorecard.AtLeast(15).And(Spec.Where<Employee>(e => e.Certified)).IsSatisfiedBy(employee).ShouldBeTrue();
        scorecard.AtLeast(20).Not().IsSatisfiedBy(employee).ShouldBeTrue();
    }

    // Control: the same criterion when T itself declares the implementation.
    private sealed class Contractor : IHasAge
    {
        public int Age { get; set; }
    }

    [Fact]
    public void P1_Control_Interface_Property_Implemented_By_T_Should_Build()
    {
        Scorecard<Contractor> scorecard = Scorecard.For<Contractor>().Add(Adult<Contractor>(), 10, "Adult");

        scorecard.AtLeast(10).ToExpression().ToString().ShouldNotContain("Ask");
    }

    // ---- P1 variants ----

    private class ExplicitBase : IHasAge
    {
        public int Years { get; set; }

        int IHasAge.Age => Years;
    }

    private sealed class ExplicitDerived : ExplicitBase;

    [Fact]
    public void P1b_Interface_Property_Implemented_Explicitly_By_A_Base_Class_Should_Build()
    {
        Scorecard<ExplicitDerived> scorecard = Scorecard.For<ExplicitDerived>().Add(Adult<ExplicitDerived>(), 10, "Adult");

        Should.NotThrow(() => scorecard.AtLeast(10).ToExpression());
    }

    private interface IKeyed<TKey>
    {
        TKey Key { get; }
    }

    private abstract class Entity<TKey> : IKeyed<TKey>
    {
        public TKey Key { get; set; } = default!;
    }

    private sealed class Order : Entity<int>
    {
        public decimal Total { get; set; }
    }

    private static Expression<Func<T, bool>> HasKey<T>(int key) where T : IKeyed<int>
    {
        return x => x.Key == key;
    }

    [Fact]
    public void P1c_Interface_Property_Implemented_By_A_Generic_Base_Class_Should_Build()
    {
        Scorecard<Order> scorecard = Scorecard.For<Order>().Add(HasKey<Order>(7), 10, "Seven").Add(o => o.Total > 5, 5, "Big");

        Should.NotThrow(() => scorecard.ToExpression());
        Should.NotThrow(() => scorecard.AtLeast(10).ToExpression());
    }

    private interface IWithDefault
    {
        int Age { get; }

        bool IsAdult => Age >= 18;
    }

    private sealed class DefaultUser : IWithDefault
    {
        public int Age { get; set; }
    }

    [Fact]
    public void P1d_Default_Interface_Property_Should_Build()
    {
        Scorecard<DefaultUser> scorecard = Scorecard.For<DefaultUser>().Add(u => ((IWithDefault)u).IsAdult, 10, "Adult");

        Should.NotThrow(() => scorecard.AtLeast(10).ToExpression());
    }

    private struct Point : IHasAge
    {
        public int Age { get; set; }
    }

    [Fact]
    public void P1e_Interface_Property_Of_A_Struct_Should_Build()
    {
        Scorecard<Point> scorecard = Scorecard.For<Point>().Add(Adult<Point>(), 10, "Adult");

        Should.NotThrow(() => scorecard.AtLeast(10).ToExpression());
    }

    // ---- P2: T's own override of a base getter ----

    private static ISpecification<Animal>? s_tier;

    private static bool Check(Animal animal) => s_tier!.IsSatisfiedBy(animal);

    private static bool CheckDog(Dog dog) => s_tier!.IsSatisfiedBy(dog);

    private class Animal
    {
        public int Legs { get; set; }

        public Func<Animal, bool>? Rule { get; set; }
    }

    private sealed class Dog : Animal
    {
        public bool Qualifies => Check(this);

        public override string ToString() => Check(this) ? "qualified" : "plain";
    }

    private sealed class Checker(Animal animal)
    {
        public bool Passes() => Check(animal);
    }

    private class LivingBase
    {
        public int Legs { get; set; }

        public virtual bool Qualifies => false;
    }

    private sealed class Cat : LivingBase
    {
        public static ISpecification<Cat>? Tier;

        public override bool Qualifies => Tier!.IsSatisfiedBy(this);
    }

    private void Report<T>(Scorecard<T> scorecard, ISpecification<T> tier, T item, out bool inMemory, out bool byExpression)
    {
        double score = scorecard.Score(item);
        inMemory = tier.IsSatisfiedBy(item);
        Expression<Func<T, bool>> expression = tier.ToExpression();
        byExpression = new[] { item }.AsQueryable().Any(expression);
        output.WriteLine($"Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}");
        output.WriteLine(expression.ToString());
    }

    // Control: the object handed as itself. Guarded, so both paths leave the criterion out.
    [Fact]
    public void P_Control_A_Negated_Bonus_Handed_The_Object_Should_Agree()
    {
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => !Check(a), 5, "Not yet qualified");
        s_tier = scorecard.AtLeast(15);

        Report(scorecard, s_tier, new Dog { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }

    [Fact]
    public void P2_A_Bonus_That_Asks_The_Threshold_Through_Ts_Own_Override_Of_A_Base_Getter_Should_Agree()
    {
        Scorecard<Cat> scorecard = Scorecard.For<Cat>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => !a.Qualifies, 5, "Not yet qualified");
        Cat.Tier = scorecard.AtLeast(15);

        Report(scorecard, Cat.Tier, new Cat { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }

    // ---- P3: the object handed after a cast to a derived type ----

    [Fact]
    public void P3_A_Bonus_Handed_The_Object_Cast_To_A_Derived_Type_Should_Agree()
    {
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => a is Dog && !CheckDog((Dog)a), 5, "Not yet qualified");
        s_tier = scorecard.AtLeast(15);

        Report(scorecard, s_tier, new Dog { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }

    [Fact]
    public void P3b_A_Bonus_Reading_A_Getter_Of_A_Derived_Type_Should_Agree()
    {
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => a is Dog && !((Dog)a).Qualifies, 5, "Not yet qualified");
        s_tier = scorecard.AtLeast(15);

        Report(scorecard, s_tier, new Dog { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }

    // ---- P4: a delegate invoked through its Invoke method ----

    [Fact]
    public void P4_A_Bonus_That_Calls_Invoke_On_A_Delegate_Should_Agree()
    {
        Func<Animal, bool> check = Check;
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => !check.Invoke(a), 5, "Not yet qualified");
        s_tier = scorecard.AtLeast(15);

        Report(scorecard, s_tier, new Dog { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }

    // Control for P4: the same delegate invoked with the call syntax.
    [Fact]
    public void P4_Control_A_Bonus_That_Invokes_A_Delegate_Should_Agree()
    {
        Func<Animal, bool> check = Check;
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => !check(a), 5, "Not yet qualified");
        s_tier = scorecard.AtLeast(15);

        Report(scorecard, s_tier, new Dog { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }

    // ---- P5: the object handed to a constructor ----

    [Fact]
    public void P5_A_Bonus_That_Hands_The_Object_To_A_Constructor_Should_Agree()
    {
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => !new Checker(a).Passes(), 5, "Not yet qualified");
        s_tier = scorecard.AtLeast(15);

        Report(scorecard, s_tier, new Dog { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }

    // ---- P8: a virtual framework method that T overrides ----

    [Fact]
    public void P8_A_Bonus_That_Calls_An_Overridden_Framework_Method_Should_Agree()
    {
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs");
        scorecard.Add(a => a.ToString() != "qualified", 5, "Not yet qualified");
        s_tier = scorecard.AtLeast(15);

        Report(scorecard, s_tier, new Dog { Legs = 4 }, out bool inMemory, out bool byExpression);

        byExpression.ShouldBe(inMemory);
    }
}
