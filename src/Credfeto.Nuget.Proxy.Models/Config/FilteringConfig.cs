using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Credfeto.Nuget.Proxy.Models.Config;

[DebuggerDisplay(
    "IncludePreRelease: {IncludePreRelease} MaxVersions: {MaxVersions} MinAge: {MinAge} MinAgeExempt: {MinAgeExempt.Count}"
)]
public sealed class FilteringConfig
{
    public FilteringConfig()
    {
        this.IncludePreRelease = true;
        this.MaxVersions = 0;
        this.MinAge = TimeSpan.Zero;
        this.MinAgeExempt = [];
    }

    public bool IncludePreRelease { get; set; }

    public int MaxVersions { get; set; }

    public TimeSpan MinAge { get; set; }

    public List<string> MinAgeExempt { get; set; }

    public bool IsEnabled => !this.IncludePreRelease || this.MaxVersions > 0 || this.MinAge > TimeSpan.Zero;
}
