using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.TestData;

public static class WalkBuilder
{
    public static readonly DateTimeOffset StartedAt = new(2025, 1, 15, 8, 30, 0, TimeSpan.FromHours(-5));

    public static WalkSummary Create(
        double distanceMeters = 100,
        Guid? id = null,
        IReadOnlyList<Location>? points = null,
        DateTimeOffset? startedAt = null,
        IReadOnlyList<WalkStop>? stops = null,
        IReadOnlyList<int>? resumeIndexes = null) =>
        new(
            id ?? Guid.NewGuid(),
            startedAt ?? StartedAt,
            TimeSpan.FromMinutes(12) + TimeSpan.FromSeconds(34),
            distanceMeters,
            points ?? new[] { LocationBuilder.At(40.0, -75.0, accuracy: 5), LocationBuilder.At(40.001, -75.0, accuracy: 5) })
        {
            Stops = stops ?? [],
            ResumeIndexes = resumeIndexes ?? [],
        };
}
