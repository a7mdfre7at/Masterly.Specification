using System.Reflection;

namespace Masterly.Specification;

/// <summary>The specification returned by <see cref="Scorecard{T}.AtLeast"/>.</summary>
internal sealed class ThresholdSpecification<T>(Scorecard<T> scorecard, double threshold) : Specification<T>
{
    // Two thresholds of one scorecard at the same value are one threshold: they leave out the same criteria, and an
    // expression that embeds one in a guard is equal by value to one that embeds the other. The strict comparison
    // that decides whether a compiled delegate is reused still needs the same instance.
    public override bool Equals(object? obj)
    {
        return obj is ThresholdSpecification<T> other && other.Is(scorecard, threshold);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(scorecard, threshold);
    }

    private bool Is(Scorecard<T> card, double value)
    {
        return ReferenceEquals(card, scorecard) && value.Equals(threshold);
    }

    /// <summary>
    /// The threshold's expression. While it is being built, probed or evaluated on this thread, it is a call to
    /// <see cref="IsSatisfiedBy"/>, which the threshold building it in a criterion leaves out. Built inside another
    /// threshold's expression, a threshold out of reach is <see langword="false"/>; and when what it leaves out
    /// depends on the thresholds being built around it, it is a call carrying that expression, which the build
    /// around it embeds, while code that evaluates it (a condition asking about another object) gets the same
    /// answer as anywhere else.
    /// </summary>
    public override Expression<Func<T, bool>> ToExpression()
    {
        ThresholdBuild? outer = ThresholdScope.Build;
        ParameterExpression parameter = Expression.Parameter(typeof(T), "x");

        if (ThresholdScope.Probing || ThresholdScope.IsEvaluating(this) || outer is not null && outer.Closes(this))
            return Call(parameter, null);

        ThresholdBuild build = new(this, outer);
        ThresholdScope.Build = build;
        Expression body;

        try
        {
            if (outer is not null && IsOutOfReach(build))
            {
                body = Expression.Constant(false);
            }
            else
            {
                Expression<Func<T, double>> score = scorecard.ToExpression(build);
                parameter = score.Parameters[0];
                body = Expression.GreaterThanOrEqual(score.Body, Expression.Constant(threshold));
            }
        }
        finally
        {
            ThresholdScope.Build = outer;
        }

        if (build.Reached < build.Index)
        {
            outer?.Reached = Math.Min(outer.Reached, build.Reached);
            return Call(parameter, build.Reached < 0 ? null : body);
        }

        return SpanCallNormalizer.Normalize(Expression.Lambda<Func<T, bool>>(body, parameter));
    }

    private Expression<Func<T, bool>> Call(ParameterExpression parameter, Expression? expression)
    {
        return Expression.Lambda<Func<T, bool>>(
            Expression.Call(typeof(ThresholdSpecification<T>).GetMethod(nameof(Asked), BindingFlags.NonPublic | BindingFlags.Static)!, Expression.Constant(this), parameter,
                expression is null ? Expression.Constant(null, typeof(Func<bool>)) : Expression.Lambda<Func<bool>>(expression)),
            parameter);
    }

    /// <summary>
    /// Records that <paramref name="threshold"/> is evaluating <paramref name="obj"/>, or, when it already is,
    /// throws so the innermost evaluation leaves out the criterion that asked again.
    /// </summary>
    private static void Enter(ThresholdSpecification<T> threshold, T obj)
    {
        List<(object Threshold, object? Obj, int Depth)> evaluating = ThresholdScope.Evaluating;

        foreach ((object Threshold, object? Obj, int Depth) entry in evaluating)
        {
            if (entry.Threshold.Equals(threshold) && IsSame(entry.Obj, obj))
            {
                MemoizationScope.Cut(entry.Depth);
                throw new ThresholdSelfReferenceException();
            }
        }

        evaluating.Add((threshold, obj, MemoizationScope.Depth));
    }

    // The same instance for a class, an equal value for a struct.
    private static bool IsSame(object? entry, T obj)
    {
        return typeof(T).IsValueType
            ? entry is null ? obj is null : entry is T value && EqualityComparer<T>.Default.Equals(value, obj)
            : ReferenceEquals(entry, obj);
    }

    public override bool IsSatisfiedBy(T obj)
    {
        List<(object Threshold, object? Obj, int Depth)> evaluating = ThresholdScope.Evaluating;
        Enter(this, obj);
        ThresholdBuild? build = ThresholdScope.Build;
        ThresholdScope.Build = null;

        try
        {
            double score = 0d;
            int lastNotPositive = LastNotPositive(scorecard.Criteria);

            for (int i = 0; i < scorecard.Criteria.Count; i++)
            {
                if (i > lastNotPositive && score >= threshold)
                    return true;

                ScoreCriterion<T> criterion = scorecard.Criteria[i];

                try
                {
                    if (CriterionEvaluator.Satisfies(criterion.Specification, obj) && !Reaches(criterion.Specification, t => IsEvaluatingSame(t, obj)))
                        score += criterion.Weight;
                }
                catch (ThresholdSelfReferenceException)
                {
                }
            }

            return score >= threshold;
        }
        finally
        {
            ThresholdScope.Build = build;
            evaluating.RemoveAt(evaluating.Count - 1);
        }
    }

    // Whether a threshold is being evaluated for the same object; what is left out for it then depends on that
    // evaluation, the first of them at the lowest depth.
    private static bool IsEvaluatingSame(object threshold, T obj)
    {
        foreach ((object Threshold, object? Obj, int Depth) entry in ThresholdScope.Evaluating)
        {
            if (entry.Threshold.Equals(threshold) && IsSame(entry.Obj, obj))
            {
                MemoizationScope.Cut(entry.Depth);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="specification"/>'s expression holds a threshold that <paramref name="closes"/>, in
    /// which case <see cref="ToExpression"/> leaves the criterion out. <see cref="IsSatisfiedBy"/> leaves it out
    /// too, even when its evaluation never asks the threshold (a short-circuit or a condition): there every
    /// threshold being evaluated for the same object closes, as the thresholds being built do in the enclosing
    /// threshold's expression. While probing, no threshold is expanded: each is built as a call to its
    /// <see cref="IsSatisfiedBy"/>, so code that evaluates it during the probe (the condition of
    /// <c>OnlyWhen(Func&lt;bool&gt;)</c>) gets the same answer as outside.
    /// </summary>
    private static bool Reaches(ISpecification<T> specification, Func<object, bool> closes)
    {
        bool probing = ThresholdScope.Probing;
        ThresholdScope.Probing = true;

        try
        {
            ThresholdCallVisitor calls = new();
            calls.Visit(specification.ToExpression());
            return calls.Closes(closes);
        }
        catch (ThresholdSelfReferenceException)
        {
            return true;
        }
        finally
        {
            ThresholdScope.Probing = probing;
        }
    }

    /// <summary>
    /// Whether the threshold stays out of reach even if every criterion that is not left out scores
    /// its positive weight. A threshold built inside another one's expression is then built as
    /// <see langword="false"/> without expanding its criteria, which keeps chains of bonus tiers small.
    /// A criterion is left out when it <see cref="Reaches"/> a threshold being built, also through a
    /// wrapper or a composite (a named tier, or a tier combined with another specification).
    /// </summary>
    private bool IsOutOfReach(ThresholdBuild build)
    {
        double reachable = 0d;

        foreach (ScoreCriterion<T> criterion in scorecard.Criteria)
        {
            if (!Reaches(criterion.Specification, build.Closes))
                reachable += Math.Max(criterion.Weight, 0d);

            // Holding a threshold being evaluated, this build is a call whatever it holds.
            if (build.Reached < 0)
                return true;
        }

        return reachable < threshold;
    }

    /// <summary>
    /// Builds the guard of a criterion in the expression of the threshold <paramref name="build"/> is for: a call to <see cref="Ask"/>.
    /// </summary>
    internal static Expression Guard(ThresholdBuild build, ParameterExpression parameter, Expression condition)
    {
        return Expression.Call(typeof(ThresholdSpecification<T>).GetMethod(nameof(Ask), BindingFlags.NonPublic | BindingFlags.Static)!,
            Expression.Constant(build.Threshold), parameter, Expression.Lambda<Func<bool>>(condition));
    }

    /// <summary>
    /// Evaluates, inside a threshold's expression, a criterion that asks a specification, leaving it out
    /// when that evaluation asks the threshold again about the same object. Evaluated inside an evaluation of the
    /// same threshold for the same object (an expression of the threshold compiled earlier), it leaves out the
    /// criterion of that evaluation that asked again, as <c>IsSatisfiedBy</c> does.
    /// </summary>
    private static bool Ask(ThresholdSpecification<T> threshold, T obj, Func<bool> condition)
    {
        List<(object Threshold, object? Obj, int Depth)> evaluating = ThresholdScope.Evaluating;
        Enter(threshold, obj);
        ThresholdBuild? build = ThresholdScope.Build;
        ThresholdScope.Build = null;

        try
        {
            return condition();
        }
        catch (ThresholdSelfReferenceException)
        {
            return false;
        }
        finally
        {
            ThresholdScope.Build = build;
            evaluating.RemoveAt(evaluating.Count - 1);
        }
    }

    /// <summary>
    /// What a threshold's expression is while the threshold is being built, probed or evaluated, or while its own
    /// expression depends on a build around it: a call to its <c>IsSatisfiedBy</c>, so code that evaluates the
    /// expression gets the threshold's answer for that object. <paramref name="expression"/> is the threshold's
    /// expression inside the enclosing build, which that build puts in its place.
    /// </summary>
    private static bool Asked(ThresholdSpecification<T> threshold, T obj, Func<bool>? expression)
    {
        return threshold.IsSatisfiedBy(obj);
    }

    private static int LastNotPositive(IReadOnlyList<ScoreCriterion<T>> criteria)
    {
        int last = criteria.Count - 1;
        while (last >= 0 && criteria[last].Weight >= 0d)
            last--;

        return last;
    }
}
