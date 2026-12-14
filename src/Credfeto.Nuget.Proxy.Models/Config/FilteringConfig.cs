using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Credfeto.Nuget.Proxy.Models.Config;

[DebuggerDisplay(
    "IncludePreRelease: {IncludePreRelease} MaxVersions: {MaxVersions} MinAge: {MinAge} MinAgeExempt: {MinAgeExempt.Count} HideVulnerable: {HideVulnerable} MinVulnerabilitySeverity: {MinVulnerabilitySeverity}"
)]
public sealed class FilteringConfig
{
    public FilteringConfig()
    {
        this.IncludePreRelease = true;
        this.MaxVersions = 0;
        this.MinAge = TimeSpan.Zero;
        this.MinAgeExempt = [];
        this.HideVulnerable = false;
        this.MinVulnerabilitySeverity = VulnerabilitySeverity.Low;
    }

    public bool IncludePreRelease { get; set; }

    public int MaxVersions { get; set; }

    public TimeSpan MinAge { get; set; }

    public List<string> MinAgeExempt { get; set; }

    public bool HideVulnerable { get; set; }

    public VulnerabilitySeverity MinVulnerabilitySeverity { get; set; }

    // Vulnerable versions are only hidden from listings that are already filtered for their status, so
    // HideVulnerable does not need to switch filtering on
    public bool IsEnabled => !this.IncludePreRelease || this.MaxVersions > 0 || this.MinAge > TimeSpan.Zero;
}
