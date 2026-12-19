using System.Collections.Immutable;
using System.Linq.Expressions;
using Shouldly;

namespace Masterly.Specification.UnitTests;

/// <summary>
/// Break-it pass 2, area logic-analysis. Every test states the claimed behaviour; a failing test is a defect.
/// </summary>
public class BreakItP2LogicAnalysisTests
{
    public enum Status { New, Active, Closed }

    public sealed class User
    {
        public string? Role { get; set; }
        public string? Email { get; set; }
        public int Age { get; set; }
        public int? Score { get; set; }
        public string[]? Tags { get; set; }
        public Status Status { get; set; }
        public bool Flag { get; set; }
        public DateTime Created { get; set; }
    }

    private sealed class RawSpec(Expression<Func<User, bool>> expression) : Specification<User>
    {
        public override Expression<Func<User, bool>> ToExpression() => expression;
    }

    // ---------------------------------------------------------------------------------------------
    // F1. Trace interprets leaves; span calls the normalizer does not rewrite cannot be interpreted.
    //     The error is swallowed and reported as "not satisfied".
    // ---------------------------------------------------------------------------------------------

    // Fails on net10.0 and net11.0 (an enum is not IEquatable<T>, so C# binds to the comparer overload).
    [Fact]
    public void F1_Trace_Should_Agree_With_IsSatisfiedBy_For_An_Enum_Array_Contains()
    {
        Status[] open = [Status.New, Status.Active];
        ISpecification<User> spec = Spec.Where<User>(u => open.Contains(u.Status));
        User user = new() { Status = Status.Active };

        spec.IsSatisfiedBy(user).ShouldBeTrue();
        SpecificationTrace trace = spec.Trace(user);
        trace.IsSatisfied.ShouldBeTrue(trace.ToString());
    }

    // Fails on net10.0 and net11.0. Here the trace says PASS for an object the specification rejects.
    [Fact]
    public void F1_Trace_Should_Agree_With_IsSatisfiedBy_For_A_Negated_Enum_Array_Contains()
    {
        Status[] open = [Status.New, Status.Active];
        ISpecification<User> spec = Spec.Where<User>(u => !open.Contains(u.Status));
        User user = new() { Status = Status.Active };

        spec.IsSatisfiedBy(user).ShouldBeFalse();
        SpecificationTrace trace = spec.Trace(user);
        trace.IsSatisfied.ShouldBeFalse(trace.ToString());
    }

    // Fails on net10.0 and net11.0.
    [Fact]
    public void F1_Trace_Should_Agree_With_IsSatisfiedBy_For_A_Nullable_Array_Contains()
    {
        int?[] scores = [null, 5];
        ISpecification<User> spec = Spec.Where<User>(u => scores.Contains(u.Score));
        User user = new() { Score = 5 };

        spec.IsSatisfiedBy(user).ShouldBeTrue();
        SpecificationTrace trace = spec.Trace(user);
        trace.IsSatisfied.ShouldBeTrue(trace.ToString());
    }

    // Fails on net10.0 and net11.0.
    [Fact]
    public void F1_Trace_Should_Agree_With_IsSatisfiedBy_For_Contains_With_A_Comparer()
    {
        ISpecification<User> spec = Spec.Where<User>(u => u.Tags!.Contains("VIP", StringComparer.OrdinalIgnoreCase));
        User user = new() { Tags = ["vip"] };

        spec.IsSatisfiedBy(user).ShouldBeTrue();
        SpecificationTrace trace = spec.Trace(user);
        trace.IsSatisfied.ShouldBeTrue(trace.ToString());
    }

    // Fails on every target framework.
    [Fact]
    public void F1_Trace_Should_Agree_With_IsSatisfiedBy_For_A_Span_Method_Left_As_Written()
    {
        int[] ids = [4, 7];
        ISpecification<User> spec = Spec.Where<User>(u => ids.IndexOf(u.Age) >= 0);
        User user = new() { Age = 4 };

        spec.IsSatisfiedBy(user).ShouldBeTrue();
        SpecificationTrace trace = spec.Trace(user);
        trace.IsSatisfied.ShouldBeTrue(trace.ToString());
    }

    // Fails on net10.0 and net11.0: the guard blames a condition that passed.
    [Fact]
    public void F1_Guard_Should_Not_Blame_A_Condition_That_Passed()
    {
        Status[] open = [Status.New, Status.Active];
        ISpecification<User> spec = Spec.Where<User>(u => open.Contains(u.Status)).And(Spec.Where<User>(u => u.Age >= 18));
        User user = new() { Status = Status.Active, Age = 10 };

        SpecificationNotSatisfiedException exception =
            Should.Throw<SpecificationNotSatisfiedException>(() => spec.EnsureSatisfiedBy(user));
        exception.Message.ShouldNotContain("could not be evaluated");
    }

    // ---------------------------------------------------------------------------------------------
    // F2. Constants are compared with Equals / element by element, which is weaker than "behaves the same".
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void F2_IsEquivalentTo_Should_Not_Hold_For_Sets_With_Different_Comparers()
    {
        HashSet<string> insensitive = new(StringComparer.OrdinalIgnoreCase) { "admin" };
        HashSet<string> sensitive = ["admin"];
        ISpecification<User> a = Spec.Where<User>(u => insensitive.Contains(u.Role!));
        ISpecification<User> b = Spec.Where<User>(u => sensitive.Contains(u.Role!));
        User shouting = new() { Role = "ADMIN" };

        // The counter-example.
        a.IsSatisfiedBy(shouting).ShouldBeTrue();
        b.IsSatisfiedBy(shouting).ShouldBeFalse();

        a.IsEquivalentTo(b).ShouldBeFalse();
    }

    [Fact]
    public void F2_Entails_Should_Not_Hold_For_Sets_With_Different_Comparers()
    {
        ICollection<string> insensitive = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "admin" };
        ICollection<string> exact = new List<string> { "admin" };
        ISpecification<User> a = Spec.Where<User>(u => insensitive.Contains(u.Role!));
        ISpecification<User> b = Spec.Where<User>(u => exact.Contains(u.Role!));
        User shouting = new() { Role = "ADMIN" };

        a.IsSatisfiedBy(shouting).ShouldBeTrue();
        b.IsSatisfiedBy(shouting).ShouldBeFalse();

        a.Entails(b).ShouldBeFalse();
    }

    [Fact]
    public void F2_Simplify_Should_Keep_Matching_What_The_Original_Matches_Sets()
    {
        HashSet<string> insensitive = new(StringComparer.OrdinalIgnoreCase) { "admin" };
        HashSet<string> sensitive = ["admin"];
        ISpecification<User> miscased = Spec.Where<User>(u => insensitive.Contains(u.Role!))
            .And(Spec.Where<User>(u => sensitive.Contains(u.Role!)).Not());
        User shouting = new() { Role = "ADMIN" };

        miscased.IsSatisfiedBy(shouting).ShouldBeTrue();

        ISpecification<User> simplified = miscased.Simplify();
        simplified.IsSatisfiedBy(shouting).ShouldBeTrue("simplified to: " + simplified.ToExpression());
    }

    [Fact]
    public void F2_IsEquivalentTo_Should_Not_Hold_For_The_Same_Instant_At_Different_Offsets()
    {
        DateTimeOffset utc = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        DateTimeOffset plusTwo = new(2024, 1, 1, 2, 0, 0, TimeSpan.FromHours(2));
        ISpecification<User> a = Spec.Where<User>(u => u.Created > utc.AddDays(-7).DateTime);
        ISpecification<User> b = Spec.Where<User>(u => u.Created > plusTwo.AddDays(-7).DateTime);
        User user = new() { Created = new DateTime(2023, 12, 25, 1, 0, 0) };

        a.IsSatisfiedBy(user).ShouldBeTrue();
        b.IsSatisfiedBy(user).ShouldBeFalse();

        a.IsEquivalentTo(b).ShouldBeFalse();
    }

    [Fact]
    public void F2_Simplify_Should_Keep_Matching_What_The_Original_Matches_Offsets()
    {
        DateTimeOffset utc = new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        DateTimeOffset plusTwo = new(2024, 1, 1, 2, 0, 0, TimeSpan.FromHours(2));
        ISpecification<User> spec = Spec.Where<User>(
            u => u.Created > plusTwo.AddDays(-7).DateTime || u.Created > utc.AddDays(-7).DateTime);
        User user = new() { Created = new DateTime(2023, 12, 25, 1, 0, 0) };

        spec.IsSatisfiedBy(user).ShouldBeTrue();

        ISpecification<User> simplified = spec.Simplify();
        simplified.IsSatisfiedBy(user).ShouldBeTrue("simplified to: " + simplified.ToExpression());
    }

    // ---------------------------------------------------------------------------------------------
    // F4. Equality is not symmetric and does not agree with the hash code.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void F4_Equal_Specifications_Should_Have_Equal_Hash_Codes()
    {
        IReadOnlyList<int> list = new List<int> { 1, 2 };
        IReadOnlyList<int> immutable = ImmutableArray.Create(1, 2);
        ISpecification<User> a = Spec.Where<User>(u => list.Contains(u.Age));
        ISpecification<User> b = Spec.Where<User>(u => immutable.Contains(u.Age));
        SpecificationEqualityComparer<User> comparer = SpecificationEqualityComparer<User>.Instance;

        comparer.Equals(a, b).ShouldBeTrue();
        comparer.GetHashCode(a).ShouldBe(comparer.GetHashCode(b));
    }

    [Fact]
    public void F4_Equality_Should_Be_Symmetric()
    {
        IReadOnlyList<int> list = new List<int> { 1, 2 };
        IReadOnlyList<int> immutable = ImmutableArray.Create(1, 2);
        ISpecification<User> a = Spec.Where<User>(u => list.Contains(u.Age));
        ISpecification<User> b = Spec.Where<User>(u => immutable.Contains(u.Age));
        SpecificationEqualityComparer<User> comparer = SpecificationEqualityComparer<User>.Instance;

        comparer.Equals(b, a).ShouldBe(comparer.Equals(a, b));
    }

    [Fact]
    public void F4_An_Equal_Specification_Should_Be_Found_In_A_Dictionary()
    {
        IEnumerable<char> array = new[] { 'A', 'B' };
        IEnumerable<char> text = "AB";
        ISpecification<User> a = Spec.Where<User>(u => array.Contains(u.Role![0]));
        ISpecification<User> b = Spec.Where<User>(u => text.Contains(u.Role![0]));
        SpecificationEqualityComparer<User> comparer = SpecificationEqualityComparer<User>.Instance;

        comparer.Equals(a, b).ShouldBeTrue();
        Dictionary<ISpecification<User>, string> cache = new(comparer) { [b] = "cached" };
        cache.ContainsKey(a).ShouldBeTrue();
    }

    // ---------------------------------------------------------------------------------------------
    // F5. A condition that throws counts as "not satisfied", and a negation turns that into PASS.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void F5_Trace_Should_Not_Report_Pass_When_The_Specification_Cannot_Be_Evaluated()
    {
        ISpecification<User> external = Spec.Where<User>(u => u.Email!.EndsWith("@corp.com")).Not();
        User user = new() { Email = null };

        Should.Throw<NullReferenceException>(() => external.IsSatisfiedBy(user));

        SpecificationTrace trace = external.Trace(user);
        trace.IsSatisfied.ShouldBeFalse(trace.ToString());
    }

    // ---------------------------------------------------------------------------------------------
    // F6. The tree is read through Cached() from the live inner specification, not from the snapshot
    //     that Cached() evaluates.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void F6_Trace_Should_Agree_With_IsSatisfiedBy_For_A_Cached_Specification()
    {
        bool enabled = false;
        ISpecification<User> adult = Spec.Where<User>(u => u.Age >= 18);
        ISpecification<User> cached = adult.OnlyWhen(() => enabled).Cached();
        enabled = true;
        User minor = new() { Age = 10 };

        // Cached() took its snapshot while the rule was switched off.
        cached.IsSatisfiedBy(minor).ShouldBeTrue();

        SpecificationTrace trace = cached.Trace(minor);
        trace.IsSatisfied.ShouldBeTrue(trace.ToString());
    }

    [Fact]
    public void F6_IsEquivalentTo_Should_Not_Hold_For_A_Cached_Snapshot_That_Differs()
    {
        bool enabled = false;
        ISpecification<User> adult = Spec.Where<User>(u => u.Age >= 18);
        ISpecification<User> cached = adult.OnlyWhen(() => enabled).Cached();
        enabled = true;
        User minor = new() { Age = 10 };

        cached.IsSatisfiedBy(minor).ShouldBeTrue();
        adult.IsSatisfiedBy(minor).ShouldBeFalse();

        cached.IsEquivalentTo(adult).ShouldBeFalse();
    }

    // ---------------------------------------------------------------------------------------------
    // F7. The Enumerable form throws for a null array where the span form the lambda was written
    //     with returns false.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void F7_Normalization_Should_Not_Change_The_Result_For_A_Null_Array()
    {
        Expression<Func<User, bool>> lambda = u => u.Tags!.Contains("vip");
        User user = new() { Tags = null };

        lambda.Compile()(user).ShouldBeFalse();

        Spec.Where(lambda).IsSatisfiedBy(user).ShouldBeFalse();
    }

    [Fact]
    public void F7_Evaluate_Should_Agree_With_IsSatisfiedBy_For_A_Null_Array()
    {
        ISpecification<User> spec = new RawSpec(u => u.Tags!.Contains("vip"));
        User user = new() { Tags = null };

        spec.IsSatisfiedBy(user).ShouldBeFalse();
        spec.Evaluate(user).IsSatisfied.ShouldBeFalse();
    }

    // ---------------------------------------------------------------------------------------------
    // F8. Absorption removes a term that was evaluated before, and so guarded, a later one.
    // ---------------------------------------------------------------------------------------------

    [Fact]
    public void F8_Simplify_Should_Not_Throw_Where_The_Original_Answers_And()
    {
        ISpecification<User> spec = Spec.Where<User>(
            u => (u.Email != null || u.Flag) && u.Email!.Length > 3 && u.Email != null);
        User user = new() { Email = null, Flag = false };

        spec.IsSatisfiedBy(user).ShouldBeFalse();

        ISpecification<User> simplified = spec.Simplify();
        Should.NotThrow(() => simplified.IsSatisfiedBy(user), "simplified to: " + simplified.ToExpression());
    }

    [Fact]
    public void F8_Simplify_Should_Not_Throw_Where_The_Original_Answers_Or()
    {
        ISpecification<User> spec = Spec.Where<User>(
            u => (u.Email == null && u.Flag) || u.Email!.Length > 3 || u.Email == null);
        User user = new() { Email = null, Flag = true };

        spec.IsSatisfiedBy(user).ShouldBeTrue();

        ISpecification<User> simplified = spec.Simplify();
        Should.NotThrow(() => simplified.IsSatisfiedBy(user), "simplified to: " + simplified.ToExpression());
    }
}

/// <summary>
/// Break-it pass 2, F3: recursion depth. A failing run here is a stack overflow that kills the test
/// process, so the tests only do their work when BREAKIT_DEPTH is set, and are run one at a time.
/// </summary>
public class BreakItP2DeepChainTests
{
    public sealed class Row
    {
        public int Id { get; set; }
    }

    private sealed class RawSpec(Expression<Func<Row, bool>> expression) : Specification<Row>
    {
        public override Expression<Func<Row, bool>> ToExpression() => expression;
    }

    private static int Depth => int.Parse(Environment.GetEnvironmentVariable("BREAKIT_DEPTH") ?? "0");

    private static Expression<Func<Row, bool>> Chain(int depth)
    {
        ParameterExpression row = Expression.Parameter(typeof(Row), "r");
        Expression id = Expression.Property(row, nameof(Row.Id));
        Expression body = Expression.Equal(id, Expression.Constant(0));
        for (int i = 1; i < depth; i++)
            body = Expression.OrElse(body, Expression.Equal(id, Expression.Constant(i)));

        return Expression.Lambda<Func<Row, bool>>(body, row);
    }

    private static ISpecification<Row> AnyOf(int depth) =>
        Specifications.AnyOf(Enumerable.Range(0, depth).Select(i => Spec.Where<Row>(r => r.Id == i)).ToArray());

    // Baseline: the expression itself compiles and runs at this depth.
    [Fact]
    public void Baseline_The_Chain_Should_Compile_And_Run()
    {
        if (Depth == 0)
            return;

        Chain(Depth).Compile()(new Row { Id = Depth - 1 }).ShouldBeTrue();
    }

    // Baseline: one evaluation of the composite works.
    [Fact]
    public void Baseline_AnyOf_Should_Be_Evaluated_Once()
    {
        if (Depth == 0)
            return;

        AnyOf(Depth).IsSatisfiedBy(new Row { Id = Depth - 1 }).ShouldBeTrue();
    }

    // The second evaluation compares the new tree with the cached one, recursively.
    [Fact]
    public void AnyOf_Should_Be_Evaluated_Twice()
    {
        if (Depth == 0)
            return;

        ISpecification<Row> any = AnyOf(Depth);

        any.IsSatisfiedBy(new Row { Id = Depth - 1 }).ShouldBeTrue();
        any.IsSatisfiedBy(new Row { Id = Depth - 1 }).ShouldBeTrue();
    }

    [Fact]
    public void Structural_Equality_Should_Survive_A_Long_Chain()
    {
        if (Depth == 0)
            return;

        new RawSpec(Chain(Depth)).IsStructurallyEqualTo(new RawSpec(Chain(Depth))).ShouldBeTrue();
    }

    [Fact]
    public void Evaluate_Should_Survive_A_Long_Chain()
    {
        if (Depth == 0)
            return;

        new RawSpec(Chain(Depth)).Evaluate(new Row { Id = Depth - 1 }).IsSatisfied.ShouldBeTrue();
    }

    [Fact]
    public void Explain_Should_Survive_A_Long_Chain()
    {
        if (Depth == 0)
            return;

        new RawSpec(Chain(Depth)).Explain().ShouldNotBeNull();
    }
}
