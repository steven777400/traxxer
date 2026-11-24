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

    /// <summary>The places where the user stood still; absent in files written before stops were detected, and for walks without any.</summary>
    public IReadOnlyList<StopRecord>? Stops { get; init; }

    /// <summary>
    /// Indexes into <see cref="Points"/> of the first point after each resume, so the segment before it is a gap; absent in
    /// files written before walks could be resumed, and for walks that never were.
    /// </summary>
    public IReadOnlyList<int>? ResumeIndexes { get; init; }

    public static WalkRecord From(WalkSummary walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        var resumeIndexes = TrackSections.ValidIndexes(walk.Points.Count, walk.ResumeIndexes);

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
            Stops = walk.Stops.Count > 0 ? walk.Stops.Select(StopRecord.From).ToArray() : null,
            ResumeIndexes = resumeIndexes.Count > 0 ? resumeIndexes : null,
        };
    }

    /// <summary>Rebuilds the walk this record was made from.</summary>
    public WalkSummary ToSummary() =>
        new(Id, StartedAt, Duration, DistanceMeters, Points.Select(point => point.ToLocation()).ToArray())
        {
            Name = Name,
            NameIsAutomatic = NameIsAutomatic,
            NamePending = NamePending,
            Stops = Stops?.Select(stop => stop.ToStop()).ToArray() ?? [],
            ResumeIndexes = TrackSections.ValidIndexes(Points.Count, ResumeIndexes),
        };
}

/// <summary>On-disk representation of one stop: where it was, when it began and how long it lasted.</summary>
public sealed record StopRecord(
    double Latitude,
    double Longitude,
    double? Altitude,
    DateTimeOffset StartedAt,
    TimeSpan Duration)
{
    public static StopRecord From(WalkStop stop)
    {
        ArgumentNullException.ThrowIfNull(stop);

        return new StopRecord(
            stop.Location.Latitude,
            stop.Location.Longitude,
            stop.Location.Altitude,
            stop.StartedAt,
            stop.Duration);
    }

    public WalkStop ToStop() =>
        new(
            new Location(Latitude, Longitude)
            {
                Altitude = Altitude,
                Timestamp = StartedAt,
            },
            StartedAt,
            Duration);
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
