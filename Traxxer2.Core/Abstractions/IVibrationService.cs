namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Buzzes the device vibration motor to alert the user (for example when a walk stops automatically).
/// Implementations own all platform specifics and must never throw.
/// </summary>
public interface IVibrationService
{
    /// <summary>
    /// Plays <paramref name="pattern"/> on the device vibration motor at maximum supported amplitude. Does nothing
    /// when unsupported or when the pattern contains no positive on-pulses.
    /// </summary>
    void Vibrate(VibrationPattern pattern);
}
