using System.Collections.Concurrent;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Naming;

/// <summary>
/// Names a walk from the shape of its route and the places it passed: the best nearby named feature (park, trail,
/// water) from <see cref="PoiWalkNamer"/>, otherwise streets and areas from <see cref="GeocodingWalkNamer"/>.
/// For example "Lakeside Park Loop", "Mill Creek Trail Out &amp; Back" or "Elm Street → Main Street".
/// </summary>
public sealed class CompositeWalkNamer : IWalkNamer
{
    /// <summary>Optional parts (a second feature, the area) are only added while the name stays this short.</summary>
    public const int PreferredMaxLength = 40;

    /// <summary>A second feature is named too when it scores at least this share of the best one.</summary>
    const double SecondFeatureShare = 0.5;

    /// <summary>A trail is taken as followed when at least this share of the route lies along it.</summary>
    public const double FollowedTrailCoverage = 0.5;

    readonly PoiWalkNamer _poi;
    readonly GeocodingWalkNamer _geocoding;

    // Reverse geocoding results by location rounded to about 100 m, so repeated walks from home cost no lookups.
    readonly ConcurrentDictionary<(double, double), PlaceName> _placeCache = new();

    public CompositeWalkNamer(PoiWalkNamer poi, GeocodingWalkNamer geocoding)
    {
        ArgumentNullException.ThrowIfNull(poi);
        ArgumentNullException.ThrowIfNull(geocoding);

        _poi = poi;
        _geocoding = geocoding;
    }

    public async Task<string?> SuggestNameAsync(WalkSummary walk, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(walk);

        var points = walk.Points;
        if (points.Count == 0)
            return null;

        var shape = RouteShapeClassifier.Classify(points);
        var features = await _poi.FindFeaturesAsync(points, cancellationToken);
        var trail = FollowedTrail(features);

        if (shape == RouteShape.PointToPoint)
        {
            // A trail the walk follows says more about it than the streets at either end.
            if (trail is not null)
                return $"{trail} walk";

            var start = await DescribeAsync(points[0], cancellationToken);
            var end = await DescribeAsync(points[^1], cancellationToken);
            var from = start?.Street ?? start?.Area;
            var to = end?.Street ?? end?.Area;

            if (from is not null && to is not null && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                return $"{from} → {to}";

            var subject = FeatureSubject(features) ?? from ?? to;
            return subject is null ? null : WithArea($"{subject} walk", features.Count == 0 ? start?.Area ?? end?.Area : null, subject);
        }

        var suffix = shape == RouteShape.OutAndBack ? "Out & Back" : "Loop";

        if ((trail ?? FeatureSubject(features)) is { } feature)
            return $"{feature} {suffix}";

        var farthest = points[RouteSampler.FarthestFromStartIndex(points)];
        var place = await DescribeAsync(farthest, cancellationToken) ?? await DescribeAsync(points[0], cancellationToken);
        if (place is null)
            return null;

        if (place.Street is null)
            return $"{place.Area} {suffix}";

        return WithArea($"{place.Street} {suffix}", place.Area, place.Street);
    }

    /// <summary>The trail covering the most of the route, if the walk follows it for at least <see cref="FollowedTrailCoverage"/>.</summary>
    static string? FollowedTrail(IReadOnlyList<NearbyFeature> features) =>
        features
            .Where(feature => feature.IsTrail && feature.Coverage >= FollowedTrailCoverage)
            .OrderByDescending(feature => feature.Coverage)
            .FirstOrDefault()?.Name;

    /// <summary>The best feature, joined by the second best when that is nearly as prominent and the result is short.</summary>
    static string? FeatureSubject(IReadOnlyList<NearbyFeature> features)
    {
        if (features.Count == 0)
            return null;

        var best = features[0];
        if (features.Count > 1 && features[1].Score >= best.Score * SecondFeatureShare)
        {
            var both = $"{best.Name} & {features[1].Name}";
            if (both.Length <= PreferredMaxLength - 10)
                return both;
        }

        return best.Name;
    }

    static string WithArea(string name, string? area, string subject)
    {
        if (area is null || string.Equals(area, subject, StringComparison.OrdinalIgnoreCase))
            return name;

        var withArea = $"{name}, {area}";
        return withArea.Length <= PreferredMaxLength ? withArea : name;
    }

    async Task<PlaceName?> DescribeAsync(Location location, CancellationToken cancellationToken)
    {
        var key = (Math.Round(location.Latitude, 3), Math.Round(location.Longitude, 3));
        if (_placeCache.TryGetValue(key, out var cached))
            return cached;

        var place = await _geocoding.DescribeAsync(location, cancellationToken);
        if (place is not null)
            _placeCache[key] = place;

        return place;
    }
}
