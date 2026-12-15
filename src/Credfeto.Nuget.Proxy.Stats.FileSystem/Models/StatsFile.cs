using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;
using Credfeto.Nuget.Proxy.Models.Models;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.Models;

[DebuggerDisplay("Schema: {SchemaVersion}")]
internal sealed record StatsFile
{
    [JsonConstructor]
    public StatsFile(
        int schemaVersion,
        IReadOnlyList<PackageVersionStats>? versions,
        IReadOnlyList<PackageFilterStats>? filters
    )
    {
        this.SchemaVersion = schemaVersion;
        this.Versions = versions;
        this.Filters = filters;
    }

    public int SchemaVersion { get; }

    public IReadOnlyList<PackageVersionStats>? Versions { get; }

    public IReadOnlyList<PackageFilterStats>? Filters { get; }
}
