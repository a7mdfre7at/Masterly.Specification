namespace Masterly.Specification;

/// <summary>
/// Time travel: evaluate a specification at any moment, ask when an object's outcome will change, and
/// query for the objects that are about to start or stop satisfying it, all from the one rule.
/// </summary>
/// <remarks>
/// A specification depends on time through the clocks it reads: the clock of the temporal builders
/// (<c>Temporal&lt;T&gt;.For(...)</c>) and <c>DateTime.Now</c>, <c>DateTime.UtcNow</c>,
/// <c>DateTime.Today</c>, <c>DateTimeOffset.Now</c> and <c>DateTimeOffset.UtcNow</c> written in a lambda.
/// Every one of them is moved together. Clocks the specification reaches in other ways (a
/// <see cref="TimeProvider"/> called inside a method, a value captured when it was built) are not seen.
/// The specifications returned by <c>AsOf</c>, <c>Shifted</c>, <c>Entering</c> and <c>Leaving</c> move
/// the clocks each time they are evaluated, so they follow a specification whose expression changes,
/// such as <c>OnlyWhen(Func&lt;bool&gt;)</c>.
/// </remarks>
public static class TimeTravelExtensions
{
    extension<T>(ISpecification<T> specification)
    {
        /// <summary>
        /// Gets a value indicating whether the specification reads a clock, so its outcome for an
        /// unchanged object can change over time.
        /// </summary>
        public bool IsTimeDependent
        {
            get
            {
                ArgumentNullException.ThrowIfNull(specification);

                ClockSubstitution.Apply(specification.ToExpression(), static p => p, out ClockSubstitution substitution);
                return substitution.Found;
            }
        }

        /// <summary>
        /// Returns the specification as it is evaluated at a fixed instant, whatever the time when it
        /// runs. It translates wherever the original does: the instant reaches the database as a parameter.
        /// </summary>
        public ISpecification<T> AsOf(DateTimeOffset instant)
        {
            ArgumentNullException.ThrowIfNull(specification);

            return Rewrite(specification, p => new AdjustableTimeProvider(instant, p.LocalTimeZone));
        }

        /// <summary>
        /// Returns the specification as it will be evaluated <paramref name="offset"/> from now. Unlike
        /// <see cref="AsOf"/> it keeps following the clock; a negative offset looks into the past.
        /// </summary>
        public ISpecification<T> Shifted(TimeSpan offset)
        {
            ArgumentNullException.ThrowIfNull(specification);

            return Rewrite(specification, p => new ShiftedTimeProvider(p, offset));
        }

        /// <summary>
        /// Returns a specification for the objects that do not satisfy this one now but will at the end
        /// of the window: trials about to convert, accounts about to become eligible. Translatable.
        /// </summary>
        /// <remarks>An object that starts and stops satisfying it within the window is not included.</remarks>
        public ISpecification<T> Entering(TimeSpan within)
        {
            ArgumentNullException.ThrowIfNull(specification);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(within, TimeSpan.Zero);

            return specification.Shifted(within).AndNot(specification);
        }

        /// <summary>
        /// Returns a specification for the objects that satisfy this one now but will not at the end of
        /// the window: subscriptions about to lapse, warranties about to expire. Translatable.
        /// </summary>
        /// <remarks>An object that stops and starts satisfying it again within the window is not included.</remarks>
        public ISpecification<T> Leaving(TimeSpan within)
        {
            ArgumentNullException.ThrowIfNull(specification);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(within, TimeSpan.Zero);

            return specification.AndNot(specification.Shifted(within));
        }

        /// <summary>
        /// Computes when, between <paramref name="from"/> and <paramref name="to"/>, the object satisfies
        /// the specification, with every change located to the tick.
        /// </summary>
        /// <param name="obj">The object, which is not changed.</param>
        /// <param name="from">The start of the window.</param>
        /// <param name="to">The end of the window, which is not part of it.</param>
        /// <param name="resolution">
        /// The sampling step. A condition that changes twice within one step can be missed; by default
        /// the window is sampled about once an hour, at least 1024 and at most 65536 times.
        /// </param>
        public SpecificationTimeline Timeline(T obj, DateTimeOffset from, DateTimeOffset to, TimeSpan? resolution = null)
        {
            ArgumentNullException.ThrowIfNull(specification);
            ArgumentNullException.ThrowIfNull(obj);
            if (to <= from)
                throw new ArgumentException("The end of the window must be after its start.", nameof(to));
            if (resolution is { } step)
                ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(step, TimeSpan.Zero, nameof(resolution));

            return new TimeTravelEngine<T>(specification).Timeline(obj, from, to, resolution);
        }

        /// <summary>
        /// Finds the next instant within <paramref name="within"/> at which the object starts or stops
        /// satisfying the specification, or null when its outcome does not change in that time.
        /// </summary>
        /// <param name="obj">The object, which is not changed.</param>
        /// <param name="within">How far ahead to look.</param>
        /// <param name="timeProvider">
        /// What "now" is; by default the clock the specification's temporal conditions were built with,
        /// or the system clock.
        /// </param>
        public TimeChange? NextChange(T obj, TimeSpan within, TimeProvider? timeProvider = null)
        {
            ArgumentNullException.ThrowIfNull(specification);
            ArgumentNullException.ThrowIfNull(obj);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(within, TimeSpan.Zero);

            TimeTravelEngine<T> engine = new(specification);
            return engine.NextChange(obj, (timeProvider ?? engine.DefaultProvider).GetUtcNow(), within);
        }
    }

    extension<T>(IEnumerable<T> source)
    {
        /// <summary>
        /// Finds the items whose outcome for the specification changes within <paramref name="within"/>,
        /// soonest first, with the instant and the direction of each change. Null items are skipped.
        /// </summary>
        public IReadOnlyList<UpcomingChange<T>> UpcomingChanges(ISpecification<T> specification, TimeSpan within, TimeProvider? timeProvider = null)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(specification);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(within, TimeSpan.Zero);

            TimeTravelEngine<T> engine = new(specification);
            DateTimeOffset now = (timeProvider ?? engine.DefaultProvider).GetUtcNow();
            List<UpcomingChange<T>> changes = [];

            foreach (T item in source)
            {
                if (item is not null && engine.NextChange(item, now, within) is { } change)
                    changes.Add(new UpcomingChange<T>(item, change));
            }

            return [.. changes.OrderBy(static c => c.Change.At)];
        }
    }

    // The clocks are moved on every call, so the result follows a specification whose expression changes
    // (OnlyWhen(Func<bool>)). An unchanged expression keeps its rewritten form, and so its compiled delegate.
    private static ISpecification<T> Rewrite<T>(ISpecification<T> specification, Func<TimeProvider, TimeProvider> transform)
    {
        Tuple<Expression<Func<T, bool>>, Expression<Func<T, bool>>>? last = null;

        return new RebuiltSpecification<T>(() =>
        {
            Expression<Func<T, bool>> source = specification.ToExpression();
            if (last is { } cached && ExpressionEqualityComparer.AreEqual(cached.Item1, source, compareConstantsByValue: false))
                return cached.Item2;

            Expression<Func<T, bool>> rewritten = ClockSubstitution.Apply(source, transform, out _);
            last = Tuple.Create(source, rewritten);
            return rewritten;
        });
    }
}
