namespace Traxxer2.Core.Tracking.Filters;

/// <summary>
/// What to do with an incoming location fix. Higher values are more permissive.
/// </summary>
public enum LocationDecision
{
    /// <summary>Ignore the fix entirely.</summary>
    Reject = 0,

    /// <summary>Show the fix as the current position but do not extend the track or distance.</summary>
    UpdatePositionOnly = 1,

    /// <summary>Show the fix as the current position and add it to the track.</summary>
    AddToTrack = 2,
}
