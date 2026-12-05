using System.Diagnostics;

namespace Credfeto.Nuget.Proxy.Models.Config;

[DebuggerDisplay("IncludePreRelease: {IncludePreRelease} MaxVersions: {MaxVersions}")]
public sealed class FilteringConfig
{
    public FilteringConfig()
    {
        this.IncludePreRelease = true;
        this.MaxVersions = 0;
    }

    public bool IncludePreRelease { get; set; }

    public int MaxVersions { get; set; }

    public bool IsEnabled => !this.IncludePreRelease || this.MaxVersions > 0;
}
