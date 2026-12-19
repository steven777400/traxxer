namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Alternating on/off pulse durations (starting with an on-pulse: on, off, on, ...) played at full supported
/// amplitude by <see cref="IVibrationService"/>.
/// </summary>
public sealed record VibrationPattern(IReadOnlyList<TimeSpan> Pulses)
{
    /// <summary>Three strong pulses separated by short pauses so an auto-stopped walk is easy to feel in a pocket.</summary>
    public static VibrationPattern WalkAutoStopped { get; } = new(
    [
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(150),
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(150),
        TimeSpan.FromMilliseconds(600),
    ]);

    /// <summary>Combined duration of all positive pulse and pause segments in the pattern.</summary>
    public TimeSpan TotalDuration
    {
        get
        {
            var total = TimeSpan.Zero;
            foreach (var pulse in Pulses)
            {
                if (pulse > TimeSpan.Zero)
                    total += pulse;
            }

            return total;
        }
    }
}
