using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// break-it pass 2: Memoized() keeps the delegate it compiled on first use, so an object it has never
/// seen is judged by an expression the inner specification no longer has.
/// </summary>
public class BreakItP2MemoizedTests
{
    private sealed class Person
    {
        public int Age { get; set; }
    }

    private sealed class MinimumAge : Specification<Person>
    {
        public bool Strict { get; set; }

        public override Expression<Func<Person, bool>> ToExpression()
        {
            if (Strict)
                return p => p.Age >= 21;

            return p => true;
        }
    }

    [Fact]
    public void Memoized_Should_Judge_An_Object_It_Has_Never_Seen_By_The_Current_Expression_Of_OnlyWhen()
    {
        bool enforce = false;
        ISpecification<Person> adult = Spec.Where<Person>(p => p.Age >= 18).OnlyWhen(() => enforce);
        ISpecification<Person> memoized = adult.Memoized();

        // First use while the rule is switched off.
        memoized.IsSatisfiedBy(new Person { Age = 5 }).ShouldBeTrue();

        enforce = true;
        Person neverSeen = new() { Age = 5 };

        // The un-memoized specification and the expression both follow the switch ...
        adult.IsSatisfiedBy(neverSeen).ShouldBeFalse();
        memoized.ToExpression().Compile()(neverSeen).ShouldBeFalse();

        // ... but the memoized one answers for the expression it had on first use.
        memoized.IsSatisfiedBy(neverSeen).ShouldBeFalse();
    }

    [Fact]
    public void Memoized_Should_Judge_An_Object_It_Has_Never_Seen_By_The_Current_Expression_Of_A_Specification_Class()
    {
        MinimumAge minimumAge = new();
        ISpecification<Person> memoized = minimumAge.Memoized();

        memoized.IsSatisfiedBy(new Person { Age = 5 }).ShouldBeTrue();

        minimumAge.Strict = true;
        Person neverSeen = new() { Age = 5 };

        minimumAge.IsSatisfiedBy(neverSeen).ShouldBeFalse();
        memoized.ToExpression().Compile()(neverSeen).ShouldBeFalse();
        memoized.IsSatisfiedBy(neverSeen).ShouldBeFalse();
    }

    [Fact]
    public void Memoized_Should_Judge_An_Object_It_Has_Never_Seen_By_The_Current_Expression_Of_AndThen()
    {
        ISpecification<Person> second = Spec.Any<Person>();
        ISpecification<Person> chained = Spec.Any<Person>().AndThen(() => second);
        ISpecification<Person> memoized = chained.Memoized();

        memoized.IsSatisfiedBy(new Person { Age = 5 }).ShouldBeTrue();

        second = Spec.Where<Person>(p => p.Age >= 18);
        Person neverSeen = new() { Age = 5 };

        chained.IsSatisfiedBy(neverSeen).ShouldBeFalse();
        memoized.IsSatisfiedBy(neverSeen).ShouldBeFalse();
    }
}
