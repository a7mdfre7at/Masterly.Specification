namespace Masterly.Specification;

/// <summary>
/// Entry point for building scorecards.
/// </summary>
public static class Scorecard
{
    /// <summary>
    /// Starts a scorecard for <typeparamref name="T"/>.
    /// </summary>
    public static Scorecard<T> For<T>()
    {
        return new Scorecard<T>();
    }
}

/// <summary>
/// Scores objects by how many weighted specifications they satisfy, for ranking and for
/// "matches enough of these" rules. The score is available as an expression, so a database can
/// order and filter by it.
/// </summary>
/// <typeparam name="T">The type of the object being scored.</typeparam>
public sealed class Scorecard<T>
{
    private readonly List<ScoreCriterion<T>> _criteria = [];

    /// <summary>
    /// Gets the criteria in the order they were added.
    /// </summary>
    public IReadOnlyList<ScoreCriterion<T>> Criteria => _criteria;

    /// <summary>
    /// Gets the highest reachable score: the sum of all positive weights.
    /// </summary>
    public double MaxScore => _criteria.Where(static c => c.Weight > 0d).Sum(static c => c.Weight);

    /// <summary>
    /// Adds a criterion worth <paramref name="weight"/> points when satisfied. Use a negative weight
    /// for a penalty.
    /// </summary>
    public Scorecard<T> Add(ISpecification<T> specification, double weight, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(specification);

        string resolvedName = name ?? (specification as NamedSpecification<T>)?.Name ?? specification.Describe();
        _criteria.Add(new ScoreCriterion<T>(specification, weight, resolvedName));
        return this;
    }

    /// <summary>
    /// Adds a criterion worth <paramref name="weight"/> points when satisfied. Use a negative weight
    /// for a penalty.
    /// </summary>
    public Scorecard<T> Add(Expression<Func<T, bool>> predicate, double weight, string? name = null)
    {
        return Add((ISpecification<T>)new ExpressionSpecification<T>(predicate), weight, name);
    }

    /// <summary>
    /// Adds a criterion worth <paramref name="weight"/> points when satisfied. Use a negative weight
    /// for a penalty.
    /// </summary>
    /// <remarks>
    /// This overload exists so that an argument typed as a specification class binds here rather than
    /// being ambiguous between the interface and its implicit conversion to an expression.
    /// </remarks>
    public Scorecard<T> Add(Specification<T> specification, double weight, string? name = null)
    {
        return Add((ISpecification<T>)specification, weight, name);
    }

    /// <summary>
    /// Computes the score of an object.
    /// </summary>
    /// <remarks>
    /// Each criterion is evaluated through its specification's <see cref="ISpecification{T}.IsSatisfiedBy"/>,
    /// so a specification whose expression changes over time is always read in its current form. The
    /// weights are added in criterion order, as in <see cref="ToExpression()"/>.
    /// </remarks>
    public double Score(T obj)
    {
        double score = 0d;

        foreach (ScoreCriterion<T> criterion in _criteria)
            score += CriterionEvaluator.Satisfies(criterion.Specification, obj) ? criterion.Weight : 0d;

        return score;
    }

    /// <summary>
    /// Computes the score of an object and reports what each criterion contributed.
    /// </summary>
    public ScoreResult Evaluate(T obj)
    {
        List<ScoreContribution> contributions = _criteria
            .Select(c => new ScoreContribution(c.Name, c.Weight, CriterionEvaluator.Satisfies(c.Specification, obj)))
            .ToList();

        return new ScoreResult(contributions, MaxScore);
    }

    /// <summary>
    /// Returns the score as an expression: the sum of each weight whose specification is satisfied.
    /// It can be passed to <c>OrderByDescending</c> or <c>Select</c> on a query.
    /// </summary>
    public Expression<Func<T, double>> ToExpression()
    {
        return ToExpression(null);
    }

    /// <summary>
    /// Builds the score inside the expression of the threshold <paramref name="build"/> is for, or on its own.
    /// </summary>
    internal Expression<Func<T, double>> ToExpression(ThresholdBuild? build)
    {
        ParameterExpression parameter = Expression.Parameter(typeof(T), "x");
        Expression? sum = null;

        foreach (ScoreCriterion<T> criterion in _criteria)
        {
            Expression<Func<T, bool>> expression;
            try
            {
                expression = criterion.Specification.ToExpression();
            }
            catch (ThresholdSelfReferenceException)
            {
                continue;
            }

            // ParameterRebinder continues on a large stack when a deep criterion runs it low.
            Expression condition = ParameterRebinder.ReplaceParameters(new() { [expression.Parameters[0]] = parameter }, expression.Body);

            // A criterion that holds a threshold being built is left out; a nested threshold is replaced with the
            // expression it has inside this build.
            if (build is not null)
            {
                ThresholdCallVisitor calls = new();
                condition = calls.Visit(condition);
                bool leftOut = calls.Closes(build.Closes);
                if (build.Reached < 0)
                    break;
                if (leftOut)
                    continue;
            }

            if (IsFalse(condition))
                continue;

            SpecificationCallFinder<T> finder = new();
            finder.Visit(condition);
            if (build is not null && finder.Found)
                condition = ThresholdSpecification<T>.Guard(build, parameter, condition);

            Expression points = Expression.Condition(condition, Expression.Constant(criterion.Weight), Expression.Constant(0d));

            sum = sum is null ? points : Expression.Add(sum, points);
        }

        return Expression.Lambda<Func<T, double>>(sum ?? Expression.Constant(0d), parameter);
    }

    /// <summary>
    /// Whether a condition is <see langword="false"/> for every object, as a bonus tier out of reach is, also
    /// when it is combined with <c>And</c>. Such a criterion adds nothing to the score and is left out.
    /// </summary>
    private static bool IsFalse(Expression condition)
    {
        // With an explicit stack, so a long chain of And needs no deep stack.
        Stack<Expression> pending = new([condition]);

        while (pending.TryPop(out Expression? current))
        {
            if (current is ConstantExpression { Value: false })
                return true;

            if (current is BinaryExpression { NodeType: ExpressionType.AndAlso } both)
            {
                pending.Push(both.Right);
                pending.Push(both.Left);
            }
        }

        return false;
    }

    /// <summary>
    /// Returns a specification satisfied by objects scoring at least <paramref name="threshold"/>.
    /// </summary>
    /// <remarks>
    /// The expression is rebuilt from <see cref="ToExpression()"/> each time it is requested, so the
    /// specification agrees with <see cref="Score"/> when a criterion's expression changes over time
    /// and includes criteria added to the scorecard later. A criterion that is itself built on this
    /// specification (a bonus for reaching the threshold) is left out of the score it is compared with,
    /// so the threshold is measured on the other criteria rather than on itself. The same holds when
    /// such a criterion asks the specification only when it is evaluated: <c>IsSatisfiedBy</c> scores
    /// the criteria as <see cref="Score"/> does and leaves out the one that asks it again about the same
    /// object (the same instance for a class); asking it about another object, such as a referrer, is
    /// answered in full. A satisfied criterion whose expression is built on this specification is left
    /// out even when its evaluation does not ask it, so both paths leave out the same criteria.
    /// When thresholds depend on each other (two bonus tiers, or two scorecards rewarding each other's
    /// threshold), the criterion left out is the one that closes the cycle, so a lower tier still counts
    /// towards a higher one; that holds for scorecards of different entity types too. Two specifications returned for
    /// the same threshold are equal and count as one threshold, so either leaves out a criterion that asks the other.
    /// What is left out belongs to the expression the threshold is built into: code that evaluates the threshold
    /// while it is built or evaluated (a criterion or a condition asking another object about it, also through a
    /// composite such as <c>And</c> or <c>Not</c>, or a <c>Memoized</c> or <c>Cached</c> one) gets the answer it gets
    /// anywhere else, or, about the object being evaluated, leaves out the criterion that asked again.
    /// A criterion whose expression hands the object (or another object of type <typeparamref name="T"/>, or a
    /// sequence of them) to a specification's <c>IsSatisfiedBy</c>, to a method also handed a specification or a
    /// delegate, to a method outside the framework or to a delegate is evaluated in the threshold's expression
    /// through a guard that leaves it out when it asks the threshold again about the same object, also through a
    /// composite of the threshold or a helper that reads it from a static field; such a criterion cannot be
    /// translated by a query provider in any case. So is a criterion that asks a specification of any entity type, or
    /// a delegate, about a value read from the row (<c>p => goodCompany.IsSatisfiedBy(p.Company)</c>), since that
    /// specification can ask the threshold back. A criterion that hands such code no object of type
    /// <typeparamref name="T"/> (a specification asked about the current user) is left as written. The getter of a
    /// property of <typeparamref name="T"/> without a setter that calls a method outside the framework or a virtual
    /// one, and a user-defined operator handed an object of type <typeparamref name="T"/>, are guarded the same way.
    /// A getter that only reads fields, as an auto-property's does, and the getter of a property with a setter, which
    /// may be mapped to a column, are left as written. An interface's getter is judged by <typeparamref name="T"/>'s
    /// implementation of it, an abstract getter is guarded, and an override of a getter in a type derived from
    /// <typeparamref name="T"/> is not looked at.
    /// <c>IsSatisfiedBy</c> stops as soon as the threshold is reached and no criterion left can lower the
    /// score, so the remaining criteria are not evaluated.
    /// </remarks>
    public ISpecification<T> AtLeast(double threshold)
    {
        return new ThresholdSpecification<T>(this, threshold);
    }

    /// <summary>
    /// Orders a query by score, best first.
    /// </summary>
    public IOrderedQueryable<T> Rank(IQueryable<T> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.OrderByDescending(ToExpression());
    }

    /// <summary>
    /// Scores every item of a sequence and returns them best first. Items with equal scores keep
    /// their original order.
    /// </summary>
    public IReadOnlyList<(T Item, double Score)> Rank(IEnumerable<T> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source.Select(item => (Item: item, Score: Score(item))).OrderByDescending(static scored => scored.Score).ToList();
    }
}
