namespace Masterly.Specification;

/// <summary>
/// A clock that stands still at an instant that can be moved: fixed for <c>AsOf</c>, moved from one
/// probe to the next by the timeline search. It keeps the local time zone of the clock it replaces.
/// </summary>
internal sealed class AdjustableTimeProvider(DateTimeOffset instant, TimeZoneInfo localTimeZone) : TimeProvider
{
    internal DateTimeOffset Instant { get; set; } = instant;

    public override TimeZoneInfo LocalTimeZone { get; } = localTimeZone;

    public override DateTimeOffset GetUtcNow() => Instant.ToUniversalTime();
}
