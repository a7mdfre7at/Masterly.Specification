using Shouldly;

namespace Masterly.Specification.UnitTests;

// Break-it pass 5, area what-if-p4-fixes: proofs for the counterfactual engine. Each test states the expected
// behaviour; a failing test is a defect, a test named Control passes and shows the neighbouring case that works.
public class BreakItP5CounterfactualTests
{
    private sealed class Wide
    {
        public Int128 Big { get; set; }
        public Int128? MaybeBig { get; set; }
        public UInt128? MaybeCount { get; set; }
        public Half? MaybeSmall { get; set; }
        public int Small { get; set; }
        public long Long { get; set; }
        public Int128 Limit { get; set; }
    }

    private sealed class Post
    {
        public DateTime Created { get; set; }
        public DateTimeOffset Published { get; set; }
    }

    private sealed class Order
    {
        public string Name { get; set; } = "";
        public int Id { get; set; }
        public int[]? Codes { get; set; }

        public override string ToString() => Name;
    }

    private static string Outcome(CounterfactualResult result) => $"'{result}' with IsExhaustive = {result.IsExhaustive}";

    // ---- A: a span method other than Contains / SequenceEqual on an array ----

    [Fact]
    public void A1_Control_IsSatisfiedBy_Trace_And_Timeline_Handle_IndexOf()
    {
        ISpecification<Order> rule = Spec.Where<Order>(o => o.Codes!.IndexOf(5) >= 0).And(Spec.Where<Order>(o => o.Id > 9));
        Order order = new() { Id = 3, Codes = [5] };

        rule.IsSatisfiedBy(new Order { Id = 10, Codes = [5] }).ShouldBeTrue();
        rule.IsSatisfiedBy(new Order { Id = 10, Codes = null }).ShouldBeFalse();
        rule.IsSatisfiedBy(order).ShouldBeFalse();
        rule.Trace(order).IsSatisfied.ShouldBeFalse();
        rule.Timeline(order, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1)).IsNeverSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void A1_HowToSatisfy_Should_Not_Throw_For_IndexOf_On_An_Array()
    {
        ISpecification<Order> rule = Spec.Where<Order>(o => o.Codes!.IndexOf(5) >= 0).And(Spec.Where<Order>(o => o.Id > 9));

        CounterfactualResult result = rule.HowToSatisfy(new Order { Id = 3, Codes = [5] });

        result.Best.ShouldNotBeNull(Outcome(result));
        result.Best.ToString().ShouldBe("Id: 3 -> 10");
    }

    [Fact]
    public void A2_HowToSatisfy_Should_Not_Throw_For_IndexOf_In_A_Single_Lambda()
    {
        ISpecification<Order> rule = Spec.Where<Order>(o => o.Codes!.IndexOf(5) >= 0 && o.Id > 9);

        rule.HowToSatisfy(new Order { Id = 3, Codes = [5] }).IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void A3_HowToViolate_Should_Not_Throw_For_ContainsAny_On_An_Array()
    {
        ISpecification<Order> rule = Spec.Where<Order>(o => !o.Codes!.ContainsAny(5, 6) && o.Id > 9);
        rule.IsSatisfiedBy(new Order { Id = 10, Codes = null }).ShouldBeTrue();

        rule.HowToViolate(new Order { Id = 10, Codes = null }).IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void A4_NearMisses_Should_Not_Throw_For_IndexOf_On_An_Array()
    {
        ISpecification<Order> rule = Spec.Where<Order>(o => o.Codes!.IndexOf(5) >= 0 && o.Id > 9);
        Order[] orders = [new() { Name = "near", Id = 9, Codes = [5] }, new() { Name = "ok", Id = 12, Codes = [5] }];

        orders.NearMisses(rule).Select(m => m.Item.Name).ShouldBe(["near"]);
    }

    [Fact]
    public void A5_HowToComply_Should_Not_Throw_For_IndexOf_On_An_Array()
    {
        Policy<Order> policy = Policy.For<Order>()
            .Require(Spec.Where<Order>(o => o.Codes!.IndexOf(5) >= 0), "code 5")
            .Require(Spec.Where<Order>(o => o.Id > 9), "id above 9");

        policy.HowToComply(new Order { Id = 3, Codes = [5] }).IsAchievable.ShouldBeTrue();
    }

    // ---- B: Int128 / UInt128 / Half members that are nullable, or compared with a member of another type ----

    [Fact]
    public void B1_Control_An_Int128_Member_Compared_With_A_Literal_Is_Offered_The_Bound()
    {
        Spec.Where<Wide>(w => w.Big > 10).HowToSatisfy(new Wide { Big = 3 }).Best!.Changes[0].To.ShouldBe((Int128)11);
    }

    [Fact]
    public void B1_A_Nullable_Int128_Member_Compared_With_A_Literal_Should_Be_Offered_The_Bound()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.MaybeBig > 10);
        rule.IsSatisfiedBy(new Wide { MaybeBig = 11 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { MaybeBig = 3 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'MaybeBig: 3 -> 11' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B2_A_Nullable_UInt128_Member_Compared_With_A_Literal_Should_Be_Offered_The_Bound()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.MaybeCount >= 10u);
        rule.IsSatisfiedBy(new Wide { MaybeCount = 10 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { MaybeCount = 3 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'MaybeCount: 3 -> 10' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B3_A_Nullable_Half_Member_Compared_With_A_Converted_Value_Should_Be_Offered_The_Bound()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.MaybeSmall > (Half)1.5f);
        rule.IsSatisfiedBy(new Wide { MaybeSmall = (Half)2f }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { MaybeSmall = (Half)1f });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'MaybeSmall: 1 -> 2' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B4_Control_A_Long_Member_Compared_With_An_Int_Member_Is_Solved()
    {
        Spec.Where<Wide>(w => w.Long > w.Small).HowToSatisfy(new Wide { Long = -3, Small = 7 }).IsAchievable.ShouldBeTrue();
    }

    [Fact]
    public void B4_An_Int128_Member_Compared_With_An_Int_Member_Should_Be_Solved()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Big > w.Small);
        rule.IsSatisfiedBy(new Wide { Big = 8, Small = 7 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Big = -3, Small = 7 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Big: -3 -> 8' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B5_A_Long_Member_Compared_With_An_Int128_Member_Should_Be_Solved()
    {
        ISpecification<Wide> rule = Spec.Where<Wide>(w => w.Long > w.Limit);
        rule.IsSatisfiedBy(new Wide { Long = 8, Limit = 7 }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(new Wide { Long = -3, Limit = 7 });

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Long: -3 -> 8' works, but the result is {Outcome(result)}");
    }

    [Fact]
    public void B6_A_DateTimeOffset_Member_Compared_With_A_DateTime_Member_Should_Be_Solved()
    {
        ISpecification<Post> rule = Spec.Where<Post>(p => p.Published >= p.Created);
        Post post = new()
        {
            Created = new DateTime(2026, 3, 2, 0, 0, 0, DateTimeKind.Utc),
            Published = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero)
        };
        rule.IsSatisfiedBy(post).ShouldBeFalse();
        rule.IsSatisfiedBy(new Post { Created = post.Created, Published = new DateTimeOffset(2026, 3, 2, 0, 0, 0, TimeSpan.Zero) }).ShouldBeTrue();

        CounterfactualResult result = rule.HowToSatisfy(post);

        (result.IsAchievable || !result.IsExhaustive).ShouldBeTrue($"'Published -> 2026-03-02' works, but the result is {Outcome(result)}");
    }
}
