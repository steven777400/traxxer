using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Mapping;

public enum MapMarkerKind
{
    Stop,
    UTurn,
}

/// <summary>A tappable stop or U-turn marker on a walk.</summary>
public sealed record MapMarker(
    MapMarkerKind Kind,
    Location Location,
    DateTimeOffset OccurredAt,
    TimeSpan? StopDuration = null);
