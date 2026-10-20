using System.Diagnostics;
using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

public sealed class MauiScreenWakeService(IDeviceDisplay deviceDisplay) : IScreenWakeService
{
    public bool KeepScreenOn
    {
        get => deviceDisplay.KeepScreenOn;
        set
        {
            try
            {
                deviceDisplay.KeepScreenOn = value;
            }
            catch (Exception ex) when (!value)
            {
                // A walk can now end while the app has no window (it keeps running in the background after the UI
                // closes, e.g. when location updates fail). There is then no screen flag left to release.
                Debug.WriteLine($"Could not release keep-screen-on: {ex.Message}");
            }
        }
    }
}
