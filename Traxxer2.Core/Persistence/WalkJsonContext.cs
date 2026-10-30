using System.Text.Json.Serialization;

namespace Traxxer2.Core.Persistence;

/// <summary>
/// Source-generated serialization for <see cref="WalkRecord"/> and <see cref="WalkIndexRecord"/>, so saving and
/// listing work in trimmed Release builds without reflection.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WalkRecord))]
[JsonSerializable(typeof(WalkIndexRecord))]
public sealed partial class WalkJsonContext : JsonSerializerContext;
