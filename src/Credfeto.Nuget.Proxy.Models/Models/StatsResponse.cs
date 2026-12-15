using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Credfeto.Nuget.Proxy.Models.Models;

[DebuggerDisplay("Versions: {Versions.Count} Filters: {Filters.Count}")]
public sealed record StatsResponse
{
    [JsonConstructor]
    public StatsResponse(IReadOnlyList<PackageVersionStats> versions, IReadOnlyList<PackageFilterStats> filters)
    {
        this.Versions = versions;
        this.Filters = filters;
    }

    public IReadOnlyList<PackageVersionStats> Versions { get; }

    public IReadOnlyList<PackageFilterStats> Filters { get; }
}
