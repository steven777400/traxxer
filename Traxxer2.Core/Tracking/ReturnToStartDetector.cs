using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Tracking;

/// <summary>
/// Spots when the user has walked away from the start of a walk and returned to it. Has no platform dependencies and
/// no clock of its own. Not thread-safe: callers are expected to use it from a single (UI) thread.
/// </summary>
/// <remarks>
/// To keep hovering around the start (or a single GPS spike) from stopping a walk that has barely begun, the detector
/// stays unarmed until <see cref="FixesOutsideToArm"/> consecutive fixes lie at least
/// <see cref="TrackingOptions.AutoStopDepartureMeters"/> from the start. Once armed,
/// <see cref="FixesInsideToStop"/> consecutive fixes within <see cref="TrackingOptions.AutoStopArrivalRadiusMeters"/>
/// of the start set <see cref="HasReturned"/>, so a single stray fix back to the start does not stop a walk in
/// progress. Moving back outside the arrival radius clears <see cref="HasReturned"/> again (for example when the user
/// turned auto-stop off and walked past the start on an earlier lap).
/// </remarks>
public sealed class ReturnToStartDetector
{
    /// <summary>Consecutive fixes beyond the departure distance that arm return detection.</summary>
    const int FixesOutsideToArm = 2;

    /// <summary>Consecutive fixes within the arrival radius that confirm the user has returned to the start.</summary>
    const int FixesInsideToStop = 2;

    readonly TrackingOptions _options;

    Location? _start;
    int _outsideCount;
    int _insideCount;

    public ReturnToStartDetector(TrackingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options;
    }

    /// <summary>True once the user has left the start far enough that returning to it counts as finishing.</summary>
    public bool IsArmed { get; private set; }

    /// <summary>True when armed and the most recent fixes confirm the user is back at the start.</summary>
    public bool HasReturned { get; private set; }

    /// <summary>Forgets the start point and any departure or arrival progress.</summary>
    public void Reset()
    {
        _start = null;
        _outsideCount = 0;
        _insideCount = 0;
        IsArmed = false;
        HasReturned = false;
    }

    /// <summary>Begins watching for a return to <paramref name="startLocation"/>, starting unarmed.</summary>
    public void Start(Location startLocation)
    {
        ArgumentNullException.ThrowIfNull(startLocation);

        Reset();
        _start = startLocation;
    }

    /// <summary>
    /// Feeds the next accepted fix (accuracy-checked, even when movement is too small to extend the track).
    /// Returns <see cref="HasReturned"/>.
    /// </summary>
    public bool Add(Location fix)
    {
        ArgumentNullException.ThrowIfNull(fix);

        if (_start is null || _options.AutoStopArrivalRadiusMeters <= 0)
            return false;

        var distance = fix.DistanceMetersTo(_start);
        if (!IsArmed)
        {
            var departure = Math.Max(_options.AutoStopDepartureMeters, _options.AutoStopArrivalRadiusMeters);
            if (distance >= departure)
            {
                if (++_outsideCount >= FixesOutsideToArm)
                    IsArmed = true;
            }
            else
            {
                _outsideCount = 0;
            }

            return false;
        }

        if (distance <= _options.AutoStopArrivalRadiusMeters)
        {
            if (++_insideCount >= FixesInsideToStop)
                HasReturned = true;
        }
        else
        {
            _insideCount = 0;
            HasReturned = false;
        }

        return HasReturned;
    }
}
