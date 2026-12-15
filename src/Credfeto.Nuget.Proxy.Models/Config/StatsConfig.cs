using System.Diagnostics;

namespace Credfeto.Nuget.Proxy.Models.Config;

[DebuggerDisplay("Enabled: {Enabled} Path: {Path}")]
public sealed class StatsConfig
{
    public StatsConfig()
    {
        this.Enabled = true;
        this.Path = "/data/stats";
    }

    public bool Enabled { get; set; }

    public string Path { get; set; }
}
