using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>break-it follow-ups round 2, composition lane: scorecard thresholds.</summary>
public class BreakItFollowup2CompositionScorecardTests(ITestOutputHelper output)
{
    // ---- FC9: a bonus that reaches the threshold through a property getter or an operator of T ----

    private static ISpecification<Applicant>? s_qualifiedVip;

    [ThreadStatic]
    private static int t_depth;

    // Asks the composite it reads from a static field. Throws at 300 levels instead of overflowing the stack.
    private static bool IsQualifiedVip(Applicant applicant)
    {
        if (++t_depth > 300)
        {
            t_depth = 0;
            throw new InvalidOperationException("recursed 300 deep");
        }

        try
        {
            return s_qualifiedVip!.IsSatisfiedBy(applicant);
        }
        finally
        {
            if (t_depth > 0)
                t_depth--;
        }
    }

    private interface IApplicant
    {
        int Experience { get; }

        bool QualifiedVip { get; }
    }

    private sealed class Applicant : IApplicant
    {
        private int _level;
        private string? _mentor;

        public int Experience { get; set; }
        public bool HasDegree { get; set; }
        public bool IsVip { get; set; }

        // A property with a backing field written by hand, as a mapped property may have.
        public int Level
        {
            get => _level;
            set => _level = value;
        }

        // A mapped navigation loaded lazily, as Entity Framework's ILazyLoader pattern writes it: the getter runs code.
        public string? Mentor
        {
            get => Load(ref _mentor);
            set => _mentor = value;
        }

        public bool QualifiedVip => IsQualifiedVip(this);

        private static string? Load(ref string? field) => field;

        public static implicit operator bool(Applicant applicant) => IsQualifiedVip(applicant);

        public static bool operator >(Applicant applicant, int bonus) => IsQualifiedVip(applicant);

        public static bool operator <(Applicant applicant, int bonus) => !IsQualifiedVip(applicant);
    }

    private static Scorecard<Applicant> Card()
    {
        return Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => a.HasDegree, 5, "Degree");
    }

    // The bonus is left out of the threshold it asks about, so the qualified VIP (15 points) gets it: 20 in all.
    private void ShouldScoreTheBonus(Scorecard<Applicant> scorecard)
    {
        s_qualifiedVip = scorecard.AtLeast(15).And(Spec.Where<Applicant>(a => a.IsVip));
        ISpecification<Applicant> top = scorecard.AtLeast(20);
        Applicant applicant = new() { Experience = 7, HasDegree = true, IsVip = true };

        double score = scorecard.Score(applicant);
        bool inMemory = top.IsSatisfiedBy(applicant);
        bool byExpression = new[] { applicant }.AsQueryable().Any(top.ToExpression());
        output.WriteLine($"Score {score}, IsSatisfiedBy {inMemory}, expression {byExpression}");

        score.ShouldBe(20);
        inMemory.ShouldBeTrue();
        byExpression.ShouldBeTrue();
    }

    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_Through_A_Property_Getter_Should_Score()
    {
        ShouldScoreTheBonus(Card().Add(a => a.QualifiedVip, 5, "Bonus"));
    }

    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_Through_A_Conversion_Operator_Should_Score()
    {
        ShouldScoreTheBonus(Card().Add(a => a, 5, "Bonus"));
    }

    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_Through_A_Comparison_Operator_Should_Score()
    {
        ShouldScoreTheBonus(Card().Add(a => a > 0, 5, "Bonus"));
    }

    // The same getter reached through an interface (a specification written for the interface, narrowed to T).
    [Fact]
    public void A_Bonus_That_Asks_The_Threshold_Through_An_Interface_Property_Should_Score()
    {
        ShouldScoreTheBonus(Card().Add(Spec.Where<IApplicant>(a => a.QualifiedVip).Narrow<IApplicant, Applicant>(), 5, "Bonus"));
    }

    // Criteria that read properties whose getters run no code are left as written, so they still translate.
    [Fact]
    public void Criteria_Reading_Plain_Properties_Should_Not_Be_Guarded()
    {
        Scorecard<Applicant> scorecard = Card().Add(a => a.Level > 1, 5, "Level");

        string expression = scorecard.AtLeast(15).ToExpression().ToString();

        expression.ShouldNotContain("Ask");
    }

    // A property with a setter may be mapped, and a provider reads its column, not its getter.
    [Fact]
    public void Criteria_Reading_A_Property_With_A_Setter_Should_Not_Be_Guarded()
    {
        Scorecard<Applicant> scorecard = Card().Add(a => a.Mentor != null, 5, "Mentored");

        string expression = scorecard.AtLeast(15).ToExpression().ToString();

        expression.ShouldNotContain("Ask");
    }

    [Fact]
    public void Criteria_Reading_An_Interface_Property_Implemented_By_An_Auto_Property_Should_Not_Be_Guarded()
    {
        Scorecard<Applicant> scorecard = Card().Add(Spec.Where<IApplicant>(a => a.Experience >= 10).Narrow<IApplicant, Applicant>(), 5, "Senior");

        string expression = scorecard.AtLeast(15).ToExpression().ToString();

        expression.ShouldNotContain("Ask");
    }

    // ---- FC10: two thresholds of one scorecard at the same value, with a guarded criterion ----

    private static Scorecard<Applicant> Asking()
    {
        ISpecification<Applicant> graduate = Spec.Where<Applicant>(a => a.HasDegree);
        return Scorecard.For<Applicant>()
            .Add(a => a.Experience >= 5, 10, "Experienced")
            .Add(a => graduate.IsSatisfiedBy(a), 5, "Degree");
    }

    [Fact]
    public void Two_Equal_Thresholds_With_A_Guarded_Criterion_Should_Be_Equivalent_And_Structurally_Equal()
    {
        Scorecard<Applicant> scorecard = Asking();
        ISpecification<Applicant> first = scorecard.AtLeast(15);
        ISpecification<Applicant> second = scorecard.AtLeast(15);

        first.IsEquivalentTo(second).ShouldBeTrue();
        first.IsStructurallyEqualTo(second).ShouldBeTrue();
        SpecificationEqualityComparer<Applicant>.Instance.GetHashCode(first)
            .ShouldBe(SpecificationEqualityComparer<Applicant>.Instance.GetHashCode(second));
    }

    // Controls: another value, or the same value on another scorecard, is another threshold.
    [Fact]
    public void Thresholds_At_Another_Value_Or_Of_Another_Scorecard_Should_Not_Be_Structurally_Equal()
    {
        Scorecard<Applicant> scorecard = Asking();

        scorecard.AtLeast(15).IsStructurallyEqualTo(scorecard.AtLeast(10)).ShouldBeFalse();
        scorecard.AtLeast(15).IsStructurallyEqualTo(Asking().AtLeast(15)).ShouldBeFalse();
    }

    // A penalty for reaching the threshold, asked of one of two equal thresholds: the other one, which embeds it,
    // must leave it out too, or the two would compare equal and answer differently.
    [Fact]
    public void Two_Equal_Thresholds_Should_Give_The_Same_Answer_When_A_Penalty_Asks_One_Of_Them()
    {
        Scorecard<Applicant> scorecard = Scorecard.For<Applicant>().Add(a => a.Experience >= 5, 15, "Experienced");
        ISpecification<Applicant> first = scorecard.AtLeast(15);
        scorecard.Add(a => first.IsSatisfiedBy(a), -10, "Penalty");
        ISpecification<Applicant> second = scorecard.AtLeast(15);
        Applicant applicant = new() { Experience = 7 };

        bool firstInMemory = first.IsSatisfiedBy(applicant);
        bool secondInMemory = second.IsSatisfiedBy(applicant);
        bool secondByExpression = new[] { applicant }.AsQueryable().Any(second.ToExpression());
        output.WriteLine($"first {firstInMemory}, second {secondInMemory}, second's expression {secondByExpression}");

        secondInMemory.ShouldBe(firstInMemory);
        secondByExpression.ShouldBe(firstInMemory);
    }
}
