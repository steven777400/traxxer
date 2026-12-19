using Traxxer2.Core.Abstractions;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Tunable values for location acquisition and track filtering. Defaults match the original app behavior.
/// </summary>
public sealed record TrackingOptions
{
    /// <summary>Fixes reporting a horizontal accuracy worse than this are ignored.</summary>
    public double MaxAccuracyMeters { get; init; } = 25;

    /// <summary>Fixes closer than this to the last accepted track point do not extend the track.</summary>
    public double MinMovementMeters { get; init; } = 3;

    /// <summary>
    /// A track point B between neighbours A and C is removed as a GPS glitch when A–C is shorter than both
    /// A–B and B–C and both of those legs are at least this long. The minimum keeps tight turns and
    /// U-turns from being mistaken for glitches.
    /// </summary>
    public double SpikeMinLegMeters { get; init; } = 5;

    /// <summary>Timeout for a one-off "where am I" lookup before falling back to the last known location.</summary>
    public TimeSpan CurrentLocationTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Total time allowed to obtain an accurate starting fix.</summary>
    public TimeSpan ConfirmedLocationTimeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Maximum age of an accurate cached or pre-warmed fix that can be accepted immediately as the starting point of
    /// a walk without waiting for a new GPS update. <see cref="TimeSpan.Zero"/> disables cached-fix acceptance.
    /// </summary>
    public TimeSpan StartFixMaxAge { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Requested interval between location updates while tracking.</summary>
    public TimeSpan ListeningInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>How often the ongoing background-tracking notification refreshes its time and distance.</summary>
    public TimeSpan BackgroundNotificationInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// How far back recent fixes are averaged to work out the current speed when the device does not report one.
    /// </summary>
    public TimeSpan SpeedWindow { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>The current speed is unknown once no fix has been accepted for this long.</summary>
    public TimeSpan SpeedStaleAfter { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Speeds below this (in meters per second) count as standing still and are not shown.</summary>
    public double StationarySpeedMetersPerSecond { get; init; } = 0.3;

    /// <summary>
    /// Fixes that all stay within this distance (in meters) of their common center count as standing still or
    /// loitering in a limited area, so tight circles up to twice this wide are a stop too.
    /// </summary>
    public double StopRadiusMeters { get; init; } = 10;

    /// <summary>How long the user must stay within <see cref="StopRadiusMeters"/> before a stop is marked. Note:
    /// Due to stop radius, the actual stop might be shorter, since time within the radius is all counted.</summary>
    public TimeSpan StopMinDuration { get; init; } = TimeSpan.FromSeconds(120);

    /// <summary>
    /// A stop that begins within this distance (in meters) of the one that just ended, and no more than
    /// <see cref="StopMergeMaxGap"/> after it, continues that stop instead of being a new one. Someone shuffling about
    /// a spot drifts out of the stop's radius now and then; that is one long stop, not several neighbouring ones.
    /// </summary>
    public double StopMergeDistanceMeters { get; init; } = 30;

    /// <summary>
    /// The longest time between the end of a stop and the start of the next one for the two to count as one stop (see
    /// <see cref="StopMergeDistanceMeters"/>).
    /// </summary>
    public TimeSpan StopMergeMaxGap { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The radius (in meters) of the small area a knot winds about (see <see cref="KnotMinPathMeters"/>).
    /// </summary>
    public double KnotRadiusMeters { get; init; } = 10;

    /// <summary>
    /// A stretch at the end of the track whose points all lie within <see cref="KnotRadiusMeters"/> of their center is a
    /// knot, taken back to where the user arrived, once it is at least this long (in meters) along the track. GPS jitter
    /// scribbles such knots while the user stands about for less than a stop. Walking across that area covers at most
    /// twice the radius, and going in and turning back at most four times, so the default of six times the radius
    /// leaves real paths alone. 0 turns knot removal off.
    /// </summary>
    public double KnotMinPathMeters { get; init; } = 60;

    /// <summary>
    /// How far (in meters, along the track) the user must walk out before a U-turn, and back after it, for the turning
    /// point to be marked. Shorter turnarounds and GPS wobble are ignored.
    /// </summary>
    public double UTurnMinLegMeters { get; init; } = 100;

    /// <summary>
    /// How close (in meters) the way back must stay to the way out for the two to count as the same path, so a loop
    /// or a return along a parallel street is not a U-turn.
    /// </summary>
    public double UTurnRetraceToleranceMeters { get; init; } = 15;

    /// <summary>
    /// The pace (in meters per second, 3 mph by default) used to estimate the time back to the start while there is
    /// too little moving time to work out the walk's own average.
    /// </summary>
    public double ReturnFallbackSpeedMetersPerSecond { get; init; } = 1.341;

    /// <summary>
    /// How long the user must have been moving before the average speed of the walk, rather than
    /// <see cref="ReturnFallbackSpeedMetersPerSecond"/>, is used to estimate the time back to the start.
    /// </summary>
    public TimeSpan ReturnMinMovingTime { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Size (in meters) of the grid cells used to find the places where the track crosses itself when working out the
    /// way back to the start. Only affects speed, not the result.
    /// </summary>
    public double ReturnRouteGridCellMeters { get; init; } = 25;

    /// <summary>
    /// How close (in meters) two parts of the track must pass for the way back to the start to be able to switch from
    /// one to the other there. GPS jitter means a walk rarely crosses or touches its earlier path exactly, so parts of
    /// the track this close count as the same spot. 0 joins only where the track really crosses itself.
    /// </summary>
    public double ReturnRouteJoinMeters { get; init; } = 5;

    /// <summary>
    /// How close (in meters) to the walk's starting point counts as having returned to it and automatically stops
    /// tracking (once the user has left by <see cref="AutoStopDepartureMeters"/>). 0 turns auto-stop off.
    /// </summary>
    public double AutoStopArrivalRadiusMeters { get; init; } = 20;

    /// <summary>
    /// How far (in meters) from the walk's starting point the user must go before returning to it can automatically
    /// stop the walk, so hovering around the start never stops a walk that has barely begun.
    /// </summary>
    public double AutoStopDepartureMeters { get; init; } = 50;

    /// <summary>
    /// How long the background-tracking foreground service stays alive after an automatic stop so the completion
    /// vibration waveform finishes before the app loses foreground-service state while the screen is off.
    /// </summary>
    public TimeSpan AutoStopBackgroundStopDelay { get; init; } =
        VibrationPattern.WalkAutoStopped.TotalDuration + TimeSpan.FromMilliseconds(500);
}
