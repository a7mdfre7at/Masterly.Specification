namespace Masterly.Specification;

/// <summary>
/// How a provider that tracks entities should treat the results of a <see cref="QuerySpecification{T}"/>.
/// </summary>
public enum QueryTracking
{
    /// <summary>Use whatever the provider or its context is configured to do.</summary>
    Default,

    /// <summary>Track the returned entities for changes.</summary>
    Tracking,

    /// <summary>Do not track the returned entities.</summary>
    NoTracking,

    /// <summary>Do not track, but return one instance per entity even when it appears several times.</summary>
    NoTrackingWithIdentityResolution
}
