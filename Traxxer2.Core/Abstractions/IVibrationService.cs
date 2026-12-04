namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Buzzes the device vibration motor to alert the user (for example when a walk stops automatically).
/// Implementations own all platform specifics and must never throw.
/// </summary>
public interface IVibrationService
{
    /// <summary>Vibrates the device for <paramref name="duration"/>. Does nothing when unsupported.</summary>
    void Vibrate(TimeSpan duration);
}
