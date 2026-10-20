using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

public sealed class MauiScreenWakeService(IDeviceDisplay deviceDisplay) : IScreenWakeService
{
    public bool KeepScreenOn
    {
        get => deviceDisplay.KeepScreenOn;
        set => deviceDisplay.KeepScreenOn = value;
    }
}
