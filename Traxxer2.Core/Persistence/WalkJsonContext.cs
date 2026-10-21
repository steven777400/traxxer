using System.Text.Json.Serialization;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// Source-generated serialization for <see cref="WalkRecord"/>, so saving works in trimmed Release builds
/// without reflection.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WalkRecord))]
public sealed partial class WalkJsonContext : JsonSerializerContext;
