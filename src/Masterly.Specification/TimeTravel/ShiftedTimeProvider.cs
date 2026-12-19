namespace Masterly.Specification;

/// <summary>
/// A clock that runs a fixed offset ahead of (or behind) another one, and so keeps moving with it.
/// </summary>
internal sealed class ShiftedTimeProvider(TimeProvider inner, TimeSpan offset) : TimeProvider
{
    internal TimeProvider Inner { get; } = inner;

    internal TimeSpan Offset { get; } = offset;

    public override TimeZoneInfo LocalTimeZone => Inner.LocalTimeZone;

    public override DateTimeOffset GetUtcNow() => Inner.GetUtcNow() + Offset;
}
