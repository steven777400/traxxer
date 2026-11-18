using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.ViewModels;

/// <summary>The progress information shown when a walk marker is tapped.</summary>
public sealed record MapPointDetail(
    string Title,
    string ElapsedText,
    string DistanceText,
    string? StopDurationText,
    Location Location)
{
    public bool HasStopDuration => StopDurationText is not null;
}
