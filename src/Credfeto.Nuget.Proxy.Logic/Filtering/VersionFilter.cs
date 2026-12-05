using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Nuget.Proxy.Models.Config;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public sealed class VersionFilter
{
    private readonly FilteringConfig _config;

    public VersionFilter(FilteringConfig config)
    {
        this._config = config;
    }

    public bool IsEnabled => this._config.IsEnabled;

    public bool HasEnough(int candidates)
    {
        return this._config.MaxVersions > 0 && candidates >= this._config.MaxVersions;
    }

    public bool IsCandidate(string version)
    {
        return this._config.IncludePreRelease || !PackageVersionComparer.IsPreRelease(version);
    }

    public IReadOnlySet<string> SelectAllowed(IEnumerable<string> versions)
    {
        IEnumerable<string> candidates = versions.Where(this.IsCandidate).Distinct(StringComparer.OrdinalIgnoreCase);

        if (this._config.MaxVersions > 0)
        {
            candidates = candidates.OrderDescending(PackageVersionComparer.Instance).Take(this._config.MaxVersions);
        }

        return candidates.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
}
