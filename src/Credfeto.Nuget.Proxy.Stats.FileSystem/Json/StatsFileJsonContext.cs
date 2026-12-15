using System.Text.Json.Serialization;
using Credfeto.Nuget.Proxy.Stats.FileSystem.Models;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.Json;

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Serialization | JsonSourceGenerationMode.Metadata,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false,
    IncludeFields = false
)]
[JsonSerializable(typeof(StatsFile))]
internal sealed partial class StatsFileJsonContext : JsonSerializerContext;
