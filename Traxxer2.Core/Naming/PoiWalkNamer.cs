using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Maui.Devices.Sensors;

namespace Traxxer2.Core.Naming;

/// <summary>A named map feature found near a walk, with how strongly it represents the walk.</summary>
public sealed record NearbyFeature(string Name, double Score)
{
    /// <summary>True for footpaths, tracks, cycleways and hiking routes: features a walk can follow.</summary>
    public bool IsTrail { get; init; }

    /// <summary>The share (0 to 1) of the route's samples that lie along this feature.</summary>
    public double Coverage { get; init; }
}

/// <summary>
/// Finds named parks, trails and water near a route using the OpenStreetMap Overpass API. A feature scores higher the
/// more route samples lie within its bounds and the more characteristic its kind (a park beats a footpath).
/// </summary>
public sealed class PoiWalkNamer
{
    public const string DefaultEndpoint = "https://overpass-api.de/api/interpreter";
    public const double SampleIntervalMeters = 150;
    public const int MaxSamples = 30;
    public const int SearchRadiusMeters = 60;
    static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(10);

    // Roughly SearchRadiusMeters in degrees of latitude; used to widen feature bounds when counting route samples.
    const double BoundsMarginDegrees = SearchRadiusMeters / 111_195.0;

    readonly HttpClient _http;
    readonly Uri _endpoint;

    public PoiWalkNamer(HttpClient http, Uri? endpoint = null)
    {
        ArgumentNullException.ThrowIfNull(http);

        _http = http;
        _endpoint = endpoint ?? new Uri(DefaultEndpoint);
    }

    /// <summary>
    /// Returns named features near <paramref name="points"/>, best first, or an empty list when none were found or
    /// the service could not be reached.
    /// </summary>
    public async Task<IReadOnlyList<NearbyFeature>> FindFeaturesAsync(
        IReadOnlyList<Location> points, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count == 0)
            return [];

        var samples = RouteSampler.Resample(points, SampleIntervalMeters, MaxSamples);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(RequestTimeout);

        try
        {
            using var content = new FormUrlEncodedContent([new("data", BuildQuery(samples))]);
            using var response = await _http.PostAsync(_endpoint, content, timeout.Token);
            if (!response.IsSuccessStatusCode)
                return [];

            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token);

            return Score(document.RootElement, samples);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Offline, timed out, rate limited or an unexpected reply: the caller falls back to other sources.
            return [];
        }
    }

    /// <summary>Builds one Overpass query for named features within <see cref="SearchRadiusMeters"/> of the route.</summary>
    public static string BuildQuery(IReadOnlyList<Location> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);

        var line = string.Join(",", samples.Select(point =>
            point.Latitude.ToString("F6", CultureInfo.InvariantCulture) + "," +
            point.Longitude.ToString("F6", CultureInfo.InvariantCulture)));
        var around = $"(around:{SearchRadiusMeters},{line})";

        var query = new StringBuilder("[out:json][timeout:10];(");
        query.Append("nwr").Append(around).Append("[name][leisure~\"^(park|nature_reserve|garden)$\"];");
        query.Append("nwr").Append(around).Append("[name][natural~\"^(water|wood|peak|beach)$\"];");
        query.Append("way").Append(around).Append("[name][waterway~\"^(river|stream|canal)$\"];");
        query.Append("way").Append(around).Append("[name][highway~\"^(footway|path|track|cycleway|bridleway)$\"];");
        query.Append("relation").Append(around).Append("[name][route~\"^(hiking|foot)$\"];");
        query.Append(");out tags bb;");

        return query.ToString();
    }

    /// <summary>Scores the features in an Overpass JSON reply against the route samples, best first.</summary>
    public static IReadOnlyList<NearbyFeature> Score(JsonElement root, IReadOnlyList<Location> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);

        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("elements", out var elements) ||
            elements.ValueKind != JsonValueKind.Array)
            return [];

        // The same trail or river is often split into many ways: merge them by name.
        var hitsByName = new Dictionary<string, (double Weight, bool IsTrail, HashSet<int> Hits)>(StringComparer.OrdinalIgnoreCase);

        foreach (var element in elements.EnumerateArray())
        {
            if (!element.TryGetProperty("tags", out var tags) ||
                tags.ValueKind != JsonValueKind.Object ||
                GetString(tags, "name") is not { } name)
                continue;

            var weight = WeightOf(tags);
            if (weight <= 0 || !TryGetBounds(element, out var bounds))
                continue;

            var isTrail = IsTrail(tags);
            if (!hitsByName.TryGetValue(name, out var entry))
            {
                entry = (weight, isTrail, []);
                hitsByName[name] = entry;
            }
            else if (weight > entry.Weight || (isTrail && !entry.IsTrail))
            {
                hitsByName[name] = entry = (Math.Max(weight, entry.Weight), entry.IsTrail || isTrail, entry.Hits);
            }

            for (var i = 0; i < samples.Count; i++)
            {
                if (bounds.Contains(samples[i]))
                    entry.Hits.Add(i);
            }
        }

        return hitsByName
            .Where(pair => pair.Value.Hits.Count > 0)
            .Select(pair => new NearbyFeature(pair.Key, pair.Value.Weight * pair.Value.Hits.Count)
            {
                IsTrail = pair.Value.IsTrail,
                Coverage = samples.Count == 0 ? 0 : pair.Value.Hits.Count / (double)samples.Count,
            })
            .OrderByDescending(feature => feature.Score)
            .ThenBy(feature => feature.Name, StringComparer.Ordinal)
            .ToArray();
    }

    static bool IsTrail(JsonElement tags) =>
        GetString(tags, "route") is "hiking" or "foot" ||
        GetString(tags, "highway") is "footway" or "path" or "track" or "cycleway" or "bridleway";

    static double WeightOf(JsonElement tags)
    {
        switch (GetString(tags, "leisure"))
        {
            case "park" or "nature_reserve":
                return 5;
            case "garden":
                return 2;
        }

        if (GetString(tags, "route") is "hiking" or "foot")
            return 4;

        if (GetString(tags, "natural") is "water" or "wood" or "peak" or "beach")
            return 3;

        if (GetString(tags, "waterway") is "river" or "stream" or "canal")
            return 3;

        if (GetString(tags, "highway") is "footway" or "path" or "track" or "cycleway" or "bridleway")
            return 2;

        return 0;
    }

    static bool TryGetBounds(JsonElement element, out Bounds bounds)
    {
        if (element.TryGetProperty("bounds", out var b) &&
            TryGetDouble(b, "minlat", out var minLat) && TryGetDouble(b, "minlon", out var minLon) &&
            TryGetDouble(b, "maxlat", out var maxLat) && TryGetDouble(b, "maxlon", out var maxLon))
        {
            bounds = new Bounds(minLat, minLon, maxLat, maxLon).Expand(BoundsMarginDegrees);
            return true;
        }

        if (TryGetDouble(element, "lat", out var lat) && TryGetDouble(element, "lon", out var lon))
        {
            bounds = new Bounds(lat, lon, lat, lon).Expand(BoundsMarginDegrees);
            return true;
        }

        bounds = default;
        return false;
    }

    static string? GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!.Trim()
            : null;

    static bool TryGetDouble(JsonElement obj, string name, out double value)
    {
        value = 0;
        return obj.ValueKind == JsonValueKind.Object &&
            obj.TryGetProperty(name, out var element) &&
            element.ValueKind == JsonValueKind.Number &&
            element.TryGetDouble(out value);
    }

    readonly record struct Bounds(double MinLat, double MinLon, double MaxLat, double MaxLon)
    {
        public Bounds Expand(double latitudeDegrees)
        {
            var midLatitude = (MinLat + MaxLat) / 2 * Math.PI / 180;
            var longitudeDegrees = latitudeDegrees / Math.Max(Math.Cos(midLatitude), 0.01);
            return new Bounds(
                MinLat - latitudeDegrees, MinLon - longitudeDegrees, MaxLat + latitudeDegrees, MaxLon + longitudeDegrees);
        }

        public bool Contains(Location point) =>
            point.Latitude >= MinLat && point.Latitude <= MaxLat &&
            point.Longitude >= MinLon && point.Longitude <= MaxLon;
    }
}
