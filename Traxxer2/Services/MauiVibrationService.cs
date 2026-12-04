using System.Diagnostics;
using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary><see cref="IVibrationService"/> backed by MAUI Essentials vibration.</summary>
public sealed class MauiVibrationService(IVibration vibration) : IVibrationService
{
    public void Vibrate(TimeSpan duration)
    {
        if (!vibration.IsSupported)
            return;

        try
        {
            vibration.Vibrate(duration);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not vibrate device: {ex.Message}");
        }
    }
}
