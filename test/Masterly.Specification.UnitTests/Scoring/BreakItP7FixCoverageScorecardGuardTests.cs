using System.Collections;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Neighbours of the scorecard guard fixes of pass 7 (BI-7.4, BI-7.22 to BI-7.25): shapes that hand the object to
/// code of the user's and must be guarded, and shapes that hand it none and must stay as written.
/// </summary>
public class BreakItP7FixCoverageScorecardGuardTests
{
    private static ISpecification<Animal>? s_tier;

    private static bool Check(Animal animal) => s_tier!.IsSatisfiedBy(animal);

    private static bool CheckDog(Dog? dog) => s_tier!.IsSatisfiedBy(dog!);

    private static bool CheckAll(IEnumerable<Dog> dogs) => dogs.All(Check);

    private static string TypeOf(object value) => value.GetType().Name;

    private class Animal
    {
        public int Legs { get; set; }

        public DateTime Born { get; set; }

        public Dog? Puppy { get; set; }

        public List<Dog> Puppies { get; set; } = [];
    }

    private sealed class Dog : Animal;

    private sealed class Holder
    {
        public Animal? Animal { get; set; }

        public int Count { get; set; }

        public bool Passes() => Check(Animal!);
    }

    private sealed class Herd : IEnumerable<Animal>
    {
        private readonly List<Animal> _animals = [];

        public void Add(Animal animal) => _animals.Add(animal);

        public bool AllPass() => _animals.All(Check);

        public IEnumerator<Animal> GetEnumerator() => _animals.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static void ShouldAgree(Expression<Func<Animal, bool>> bonus)
    {
        Scorecard<Animal> scorecard = Scorecard.For<Animal>().Add(a => a.Legs == 4, 10, "Four legs").Add(bonus, 5, "Bonus");
        s_tier = scorecard.AtLeast(15);
        Dog dog = new() { Legs = 4 };

        Expression<Func<Animal, bool>> expression = s_tier.ToExpression();

        expression.ToString().ShouldContain("Ask");
        new[] { (Animal)dog }.AsQueryable().Any(expression).ShouldBe(s_tier.IsSatisfiedBy(dog));
    }

    private static string Threshold<T>(Expression<Func<T, bool>> criterion)
    {
        return Scorecard.For<T>().Add(criterion, 10, "Criterion").AtLeast(10).ToExpression().ToString();
    }

    [Fact]
    public void A_Bonus_Handed_The_Object_Through_As_Should_Agree()
    {
        ShouldAgree(a => !CheckDog(a as Dog));
    }

    [Fact]
    public void A_Criterion_That_Calls_DynamicInvoke_On_A_Delegate_Should_Be_Guarded()
    {
        Func<Animal, bool> check = Check;
        Threshold<Animal>(a => (bool)check.DynamicInvoke(a)!).ShouldContain("Ask");
    }

    [Fact]
    public void A_Bonus_That_Stores_The_Object_In_An_Initializer_Should_Agree()
    {
        ShouldAgree(a => !new Holder { Animal = a }.Passes());
    }

    [Fact]
    public void A_Bonus_That_Adds_The_Object_To_A_Collection_Of_Its_Own_Should_Agree()
    {
        ShouldAgree(a => !new Herd { a }.AllPass());
    }

    [Fact]
    public void A_Value_Of_A_Type_Derived_From_T_Read_From_The_Row_Should_Be_Guarded()
    {
        Threshold<Animal>(a => a.Puppy != null && CheckDog(a.Puppy)).ShouldContain("Ask");
        Threshold<Animal>(a => CheckAll(a.Puppies)).ShouldContain("Ask");
    }

    [Fact]
    public void A_Column_Boxed_For_A_Method_Taking_Object_Should_Stay_As_Written()
    {
        Threshold<Animal>(a => TypeOf(a.Legs) == "Int32").ShouldNotContain("Ask");
    }

    [Fact]
    public void A_Framework_Collection_Initializer_And_A_Default_Struct_Should_Stay_As_Written()
    {
        Threshold<Animal>(a => new List<int> { a.Legs }.Count == 1).ShouldNotContain("Ask");
        Threshold<Animal>(a => a.Born > new DateTime()).ShouldNotContain("Ask");
        Threshold<Animal>(a => new UriBuilder { Port = a.Legs }.Port == 4).ShouldNotContain("Ask");
        Threshold<Animal>(a => new Holder { Count = a.Legs }.Count == 4).ShouldNotContain("Ask");
    }

    // ---- a value-type T boxed for a method of the user's ----

    private struct Point
    {
        public int X { get; set; }
    }

    private static bool Inspect(object value) => value is Point;

    [Fact]
    public void A_Struct_Boxed_For_A_Method_Taking_Object_Should_Be_Guarded()
    {
        Threshold<Point>(p => Inspect(p)).ShouldContain("Ask");
    }

    // ---- virtual framework methods: dispatched on a sealed T, guarded on a T that can have derived types ----

    private sealed class Plain
    {
        public int Rank { get; set; }
    }

    private sealed class Fox : IComparable<Fox>
    {
        public static ISpecification<Fox>? Tier;

        public int Legs { get; set; }

        public override string ToString() => Tier!.IsSatisfiedBy(this) ? "qualified" : "plain";

        public int CompareTo(Fox? other) => Tier!.IsSatisfiedBy(this) ? 1 : 0;
    }

    [Fact]
    public void A_Framework_Virtual_Method_A_Sealed_T_Does_Not_Override_Should_Stay_As_Written()
    {
        Threshold<Plain>(p => p.ToString() != "" && p.Rank > 0).ShouldNotContain("Ask");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_Bonus_Calling_A_Framework_Method_A_Sealed_T_Overrides_Or_Implements_Should_Agree(bool viaToString)
    {
        Scorecard<Fox> scorecard = Scorecard.For<Fox>().Add(f => f.Legs == 4, 10, "Four legs");
        if (viaToString)
            scorecard.Add(f => f.ToString() != "qualified", 5, "Not yet qualified");
        else
            scorecard.Add(f => ((IComparable<Fox>)f).CompareTo(f) == 0, 5, "Not yet qualified");
        Fox.Tier = scorecard.AtLeast(15);
        Fox fox = new() { Legs = 4 };

        Expression<Func<Fox, bool>> expression = Fox.Tier.ToExpression();

        expression.ToString().ShouldContain("Ask");
        new[] { fox }.AsQueryable().Any(expression).ShouldBe(Fox.Tier.IsSatisfiedBy(fox));
    }

    // ---- a virtual framework method called on a sequence of T is not dispatched on the object ----

    private class Node
    {
        public ICollection<Node> Children { get; set; } = [];
    }

    [Fact]
    public void A_Virtual_Method_Of_A_Sequence_Of_T_Should_Stay_As_Written()
    {
        Threshold<Node>(n => n.Children.Contains(n)).ShouldNotContain("Ask");
    }

    // ---- getters as T implements or overrides them ----

    private class LivingBase
    {
        public int Legs { get; set; }

        public virtual bool Qualifies => false;
    }

    private class Middle : LivingBase
    {
        public static ISpecification<Leaf>? Tier;

        public override bool Qualifies => Tier!.IsSatisfiedBy((Leaf)this);
    }

    private sealed class Leaf : Middle;

    [Fact]
    public void A_Bonus_Reading_A_Getter_Overridden_In_A_Base_Class_Between_Should_Agree()
    {
        Scorecard<Leaf> scorecard = Scorecard.For<Leaf>().Add(l => l.Legs == 4, 10, "Four legs");
        scorecard.Add(l => !l.Qualifies, 5, "Not yet qualified");
        Middle.Tier = scorecard.AtLeast(15);
        Leaf leaf = new() { Legs = 4 };

        Expression<Func<Leaf, bool>> expression = Middle.Tier.ToExpression();

        expression.ToString().ShouldContain("Ask");
        new[] { leaf }.AsQueryable().Any(expression).ShouldBe(Middle.Tier.IsSatisfiedBy(leaf));
    }

    private abstract class Shape
    {
        public abstract int Sides { get; }
    }

    private sealed class Square : Shape
    {
        public override int Sides { get; } = 4;
    }

    [Fact]
    public void An_Abstract_Getter_T_Implements_With_An_Auto_Property_Should_Stay_As_Written()
    {
        Threshold<Square>(s => s.Sides == 4).ShouldNotContain("Ask");
    }

    private sealed class Bag : List<int>;

    [Fact]
    public void A_Framework_Interface_Property_T_Inherits_From_A_Framework_Base_Class_Should_Stay_As_Written()
    {
        Threshold<Bag>(b => ((IReadOnlyCollection<int>)b).Count > 2).ShouldNotContain("Ask");
    }

    private interface IHasLegs
    {
        int Legs { get; }
    }

    [Fact]
    public void An_Interface_T_Should_Still_Guard_Its_Getters()
    {
        Threshold<IHasLegs>(x => x.Legs == 4).ShouldContain("Ask");
    }

    // ---- an interface T reaches only through variance, and a virtual getter T's base hides with new virtual ----

    private sealed class Names : List<string>;

    private static Expression<Func<TItems, bool>> NotEmpty<TItems>() where TItems : IReadOnlyCollection<object>
    {
        return x => x.Count > 0;
    }

    [Fact]
    public void An_Interface_Property_T_Implements_Through_Variance_Should_Build()
    {
        Should.NotThrow(() => Threshold(NotEmpty<Names>()));
        Should.NotThrow(() => Threshold<Names>(n => ((IEnumerable<object>)n).GetEnumerator() != null));
    }

    private class Hidden
    {
        public virtual bool Flag => false;
    }

    private class Hiding : Hidden
    {
        public new virtual bool Flag => true;
    }

    private sealed class Hider : Hiding
    {
        public static ISpecification<Hider>? Tier;

        public override bool Flag => Tier!.IsSatisfiedBy(this);

        public int Legs { get; set; }
    }

    [Fact]
    public void A_Getter_Hidden_By_A_New_Virtual_One_Should_Be_Judged_As_T_Runs_It()
    {
        Threshold<Hider>(h => ((Hidden)h).Flag).ShouldNotContain("Ask");

        Scorecard<Hider> scorecard = Scorecard.For<Hider>().Add(h => h.Legs == 4, 10, "Four legs").Add(h => !h.Flag, 5, "Not yet qualified");
        Hider.Tier = scorecard.AtLeast(15);
        Hider hider = new() { Legs = 4 };

        Expression<Func<Hider, bool>> expression = Hider.Tier.ToExpression();

        expression.ToString().ShouldContain("Ask");
        new[] { hider }.AsQueryable().Any(expression).ShouldBe(Hider.Tier.IsSatisfiedBy(hider));
    }
}
