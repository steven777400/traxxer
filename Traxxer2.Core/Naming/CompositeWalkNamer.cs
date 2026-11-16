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

    /// <summary>How many points along a loop or out-and-back are looked up to find its most common place.</summary>
    public const int RouteSampleCount = 15;

    readonly record struct SampledPlace(PlaceName Place, double MetersFromStart);

    readonly GeocodingWalkNamer _geocoding;

    // Reverse geocoding results by location rounded to about 100 m, so repeated walks from home cost no lookups.
    readonly ConcurrentDictionary<(double, double), PlaceName> _placeCache = new();

    public CompositeWalkNamer(GeocodingWalkNamer geocoding)
    {        
        ArgumentNullException.ThrowIfNull(geocoding);

        _geocoding = geocoding;
    }

    public async Task<string?> SuggestNameAsync(WalkSummary walk, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(walk);

        var points = walk.Points;
        if (points.Count == 0)
            return null;

        var shape = RouteShapeClassifier.Classify(points);                

        if (shape == RouteShape.PointToPoint)
        {            

            var start = await DescribeAsync(points[0], cancellationToken);
            var end = await DescribeAsync(points[^1], cancellationToken);
            var from = start?.Street ?? start?.Area;
            var to = end?.Street ?? end?.Area;

            if (from is not null && to is not null && !string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
                return $"{from} → {to}";

            var subject = from ?? to;
            return subject is null ? null : WithArea($"{subject}", start?.Area ?? end?.Area, subject);
        }

        var suffix = shape == RouteShape.OutAndBack ? "Out & Back" : "Loop";        

        var sampled = new List<SampledPlace>();
        foreach (var sample in RouteSampler.EvenlySpaced(points, RouteSampleCount))
        {
            var place = await DescribeAsync(sample, cancellationToken);
            if (place is not null)
                sampled.Add(new SampledPlace(place, points[0].DistanceMetersTo(sample)));
        }

        var street = MostCommon(sampled, place => place.Street);
        if (street is not null)
        {
            var streetPlaces = sampled.Where(s => string.Equals(s.Place.Street, street, StringComparison.OrdinalIgnoreCase));
            return WithArea($"{street} {suffix}", MostCommon(streetPlaces, place => place.Area), street);
        }

        var area = MostCommon(sampled, place => place.Area);
        return area is null ? null : $"{area} {suffix}";
    }

    /// <summary>
    /// The most frequent non-null value across the sampled places. A tie goes to the value found farthest from the start,
    /// which is where the walk actually went rather than where it began and ended.
    /// </summary>
    static string? MostCommon(IEnumerable<SampledPlace> places, Func<PlaceName, string?> select) =>
        places
            .Select(p => (Name: select(p.Place), p.MetersFromStart))
            .Where(p => p.Name is not null)
            .GroupBy(p => p.Name!, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Max(p => p.MetersFromStart))
            .Select(g => g.Key)
            .FirstOrDefault();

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
