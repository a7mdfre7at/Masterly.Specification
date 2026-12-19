using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

public class NamingCoverageTests
{
    private sealed record Person(int Age);

    // Implements only the interface, so it is not a Specification<T>.
    private sealed class AdultRule : ISpecification<Person>
    {
        public bool IsSatisfiedBy(Person obj) => obj.Age >= 18;

        public Expression<Func<Person, bool>> ToExpression() => p => p.Age >= 18;
    }

    private static readonly ISpecification<Person> Adult = Spec.Where<Person>(p => p.Age >= 18);

    [Fact]
    public void Constructor_Should_Reject_A_Null_Specification()
    {
        Should.Throw<ArgumentNullException>(() => new NamedSpecification<Person>(null!, "x")).ParamName.ShouldBe("specification");
    }

    [Fact]
    public void ToString_Should_Prefer_Name_Then_Message_Then_Code_Then_Type_Name()
    {
        new NamedSpecification<Person>(Adult, "Adult", "Too young", "AGE").ToString().ShouldBe("Adult");
        new NamedSpecification<Person>(Adult, null, "Too young", "AGE").ToString().ShouldBe("Too young");
        new NamedSpecification<Person>(Adult, null, null, "AGE").ToString().ShouldBe("AGE");
        new NamedSpecification<Person>(Adult, null).ToString()
            .ShouldBe(typeof(NamedSpecification<Person>).ToString());
    }

    [Fact]
    public void Named_On_A_Named_Specification_Should_Replace_The_Name_And_Keep_The_Rest()
    {
        NamedSpecification<Person> original = Adult.WithMessage("Too young").WithCode("AGE");

        NamedSpecification<Person> renamed = original.Named("Adult");

        renamed.Name.ShouldBe("Adult");
        renamed.Message.ShouldBe("Too young");
        renamed.Code.ShouldBe("AGE");
        renamed.Inner.ShouldBeSameAs(Adult);
    }

    [Fact]
    public void WithMessage_On_A_Plain_Specification_Should_Leave_Name_And_Code_Empty()
    {
        NamedSpecification<Person> named = Adult.WithMessage("Too young");

        named.Name.ShouldBeNull();
        named.Code.ShouldBeNull();
        named.Message.ShouldBe("Too young");
        named.Inner.ShouldBeSameAs(Adult);
        named.IsSatisfiedBy(new Person(20)).ShouldBeTrue();
        named.IsSatisfiedBy(new Person(10)).ShouldBeFalse();
    }

    [Fact]
    public void WithCode_On_A_Plain_Specification_Should_Leave_Name_And_Message_Empty()
    {
        NamedSpecification<Person> named = Adult.WithCode("AGE");

        named.Name.ShouldBeNull();
        named.Message.ShouldBeNull();
        named.Code.ShouldBe("AGE");
        named.ToString().ShouldBe("AGE");
    }

    [Fact]
    public void AsSpecification_Should_Wrap_An_Interface_Only_Implementation()
    {
        AdultRule rule = new();

        Specification<Person> wrapped = rule.AsSpecification();

        wrapped.ShouldBeOfType<ExpressionSpecification<Person>>();
        wrapped.IsSatisfiedBy(new Person(30)).ShouldBeTrue();
        (!wrapped).IsSatisfiedBy(new Person(30)).ShouldBeFalse();
    }

    [Fact]
    public void AsSpecification_Should_Return_A_Specification_Class_As_Is()
    {
        Adult.AsSpecification().ShouldBeSameAs(Adult);
    }
}
