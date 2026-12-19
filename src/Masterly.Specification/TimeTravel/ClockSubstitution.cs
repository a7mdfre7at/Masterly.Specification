using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Masterly.Specification;

/// <summary>
/// Replaces every clock an expression reads with another one: the <see cref="TemporalClock"/> constants
/// of the temporal builders, and the static <c>DateTime.Now</c>, <c>DateTime.UtcNow</c>,
/// <c>DateTime.Today</c>, <c>DateTimeOffset.Now</c> and <c>DateTimeOffset.UtcNow</c> of hand-written
/// lambdas. The replacements are clock constants whose properties are read, which query providers send
/// as parameters, so the rewritten expression translates wherever the original did.
/// </summary>
internal sealed class ClockSubstitution(Func<TimeProvider, TimeProvider> transform) : ExpressionVisitor
{
    private readonly Dictionary<TemporalClock, TemporalClock> _clocks = [];
    private TemporalClock? _system;

    /// <summary>
    /// Gets a value indicating whether the expression reads a clock that is not pinned by <c>AsOf</c>.
    /// </summary>
    internal bool Found { get; private set; }

    /// <summary>
    /// Gets the time provider of the first temporal clock met, beneath any shift, which is what "now"
    /// means for the specification; null when it only reads the system clock or none.
    /// </summary>
    internal TimeProvider? FirstProvider { get; private set; }

    internal static Expression<Func<T, bool>> Apply<T>(
        Expression<Func<T, bool>> expression, Func<TimeProvider, TimeProvider> transform, out ClockSubstitution substitution)
    {
        substitution = new ClockSubstitution(transform);
        return (Expression<Func<T, bool>>)substitution.Visit(expression);
    }

    // A long chain is walked on StackGuard's large-stack thread once the caller's stack runs low.
    [return: NotNullIfNotNull(nameof(node))]
    public override Expression? Visit(Expression? node) =>
        StackGuard.HasSufficientStack() ? base.Visit(node) : StackGuard.RunOnEmptyStack(Visit, node);

    protected override Expression VisitConstant(ConstantExpression node)
    {
        if (node.Value is not TemporalClock clock || IsPinned(clock.Provider))
            return node;

        Found = true;
        FirstProvider ??= Unshifted(clock.Provider);

        if (!_clocks.TryGetValue(clock, out TemporalClock? replacement))
            _clocks[clock] = replacement = new TemporalClock(Move(clock.Provider));

        return Expression.Constant(replacement, typeof(TemporalClock));
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        if (node.Expression is null && SystemClockReading(node.Member) is { } reading)
        {
            Found = true;
            _system ??= new TemporalClock(transform(TimeProvider.System));
            return Expression.Property(Expression.Constant(_system, typeof(TemporalClock)), reading);
        }

        return base.VisitMember(node);
    }

    // A clock fixed by AsOf, or shifted from one, no longer follows time.
    private static bool IsPinned(TimeProvider provider) =>
        provider is AdjustableTimeProvider || provider is ShiftedTimeProvider shifted && IsPinned(shifted.Inner);

    // A shifted clock keeps its offset over the moved clock beneath it.
    private TimeProvider Move(TimeProvider provider) =>
        provider is ShiftedTimeProvider shifted ? new ShiftedTimeProvider(Move(shifted.Inner), shifted.Offset) : transform(provider);

    // "Now" is the clock beneath a shift: the shift itself is applied by the moved clock.
    private static TimeProvider Unshifted(TimeProvider provider) =>
        provider is ShiftedTimeProvider shifted ? Unshifted(shifted.Inner) : provider;

    private static string? SystemClockReading(MemberInfo member)
    {
        if (member.DeclaringType == typeof(DateTime))
        {
            return member.Name switch
            {
                nameof(DateTime.UtcNow) => nameof(TemporalClock.CurrentUtc),
                nameof(DateTime.Now) => nameof(TemporalClock.CurrentLocal),
                nameof(DateTime.Today) => nameof(TemporalClock.StartOfToday),
                _ => null
            };
        }

        if (member.DeclaringType == typeof(DateTimeOffset))
        {
            return member.Name switch
            {
                nameof(DateTimeOffset.UtcNow) => nameof(TemporalClock.CurrentInstant),
                nameof(DateTimeOffset.Now) => nameof(TemporalClock.CurrentLocalInstant),
                _ => null
            };
        }

        return null;
    }
}
