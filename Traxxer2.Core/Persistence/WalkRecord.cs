using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// On-disk representation of a finished walk. This is a persistence contract, not a domain type: change it only
/// together with a new <see cref="CurrentVersion"/> and a migration path for older files.
/// </summary>
public sealed record WalkRecord(
    int Version,
    Guid Id,
    DateTimeOffset StartedAt,
    TimeSpan Duration,
    double DistanceMeters,
    IReadOnlyList<TrackPointRecord> Points)
{
    public const int CurrentVersion = 1;

    /// <summary>The walk's name; absent in files written before walks were named.</summary>
    public string? Name { get; init; }

    /// <summary>True when the app chose <see cref="Name"/>; absent (false) in older files.</summary>
    public bool NameIsAutomatic { get; init; }

    /// <summary>True while <see cref="Name"/> is a placeholder; absent (false) in older files.</summary>
    public bool NamePending { get; init; }

    public static WalkRecord From(WalkSummary walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return new WalkRecord(
            CurrentVersion,
            walk.Id,
            walk.StartedAt,
            walk.Duration,
            walk.DistanceMeters,
            walk.Points.Select(TrackPointRecord.From).ToArray())
        {
            Name = walk.Name,
            NameIsAutomatic = walk.NameIsAutomatic,
            NamePending = walk.NamePending,
        };
    }

    /// <summary>Rebuilds the walk this record was made from.</summary>
    public WalkSummary ToSummary() =>
        new(Id, StartedAt, Duration, DistanceMeters, Points.Select(point => point.ToLocation()).ToArray())
        {
            Name = Name,
            NameIsAutomatic = NameIsAutomatic,
            NamePending = NamePending,
        };
}

/// <summary>On-disk representation of one recorded location. Optional sensor values are omitted when unknown.</summary>
public sealed record TrackPointRecord(
    double Latitude,
    double Longitude,
    double? Altitude,
    double? Accuracy,
    double? VerticalAccuracy,
    double? Speed,
    double? Course,
    DateTimeOffset Timestamp)
{
    public static TrackPointRecord From(Location location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return new TrackPointRecord(
            location.Latitude,
            location.Longitude,
            location.Altitude,
            location.Accuracy,
            location.VerticalAccuracy,
            location.Speed,
            location.Course,
            location.Timestamp);
    }

    public Location ToLocation() =>
        new(Latitude, Longitude)
        {
            Altitude = Altitude,
            Accuracy = Accuracy,
            VerticalAccuracy = VerticalAccuracy,
            Speed = Speed,
            Course = Course,
            Timestamp = Timestamp,
        };
}
