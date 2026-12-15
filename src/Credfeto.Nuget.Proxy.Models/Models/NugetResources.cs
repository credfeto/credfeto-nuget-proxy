using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Credfeto.Nuget.Proxy.Models.Models;

[DebuggerDisplay("{Version}")]
public sealed class NugetResources
{
    [JsonConstructor]
    public NugetResources(string version, IReadOnlyList<NugetResource> resources)
    {
        this.Version = version;
        this.Resources = resources;
    }

    public string Version { get; }

    public IReadOnlyList<NugetResource> Resources { get; }
}
