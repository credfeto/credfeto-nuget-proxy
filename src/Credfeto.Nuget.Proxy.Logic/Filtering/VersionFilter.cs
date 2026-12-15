using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Nuget.Proxy.Models.Config;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public sealed class VersionFilter
{
    private const char WILDCARD = '*';

    private readonly FilteringConfig _config;

    public VersionFilter(FilteringConfig config)
        : this(config: config, minAge: config.MinAge) { }

    private VersionFilter(FilteringConfig config, in TimeSpan minAge)
    {
        this._config = config;
        this.MinAge = minAge;
    }

    public bool IsEnabled => !this._config.IncludePreRelease || this._config.MaxVersions > 0 || this.HasMinAge;

    public TimeSpan MinAge { get; }

    public bool HideVulnerable => this._config.HideVulnerable;

    public bool HasMinAge => this.MinAge > TimeSpan.Zero;

    public VersionFilter WithoutMinAge()
    {
        return new(config: this._config, minAge: TimeSpan.Zero);
    }

    public bool IsMinAgeExempt(string packageId)
    {
        return this._config.MinAgeExempt.Exists(pattern => MatchesPattern(pattern: pattern, packageId: packageId));
    }

    private static bool MatchesPattern(string pattern, string packageId)
    {
        return pattern is [.., WILDCARD]
            ? packageId.StartsWith(value: pattern[..^1], comparisonType: StringComparison.OrdinalIgnoreCase)
            : StringComparer.OrdinalIgnoreCase.Equals(x: pattern, y: packageId);
    }

    public DateTimeOffset? GetPublishedCutoff(in DateTimeOffset now)
    {
        if (!this.HasMinAge)
        {
            return null;
        }

        // A MinAge reaching back before the earliest representable date holds back every dated version
        return now - DateTimeOffset.MinValue <= this.MinAge ? DateTimeOffset.MinValue : now - this.MinAge;
    }

    public static bool IsTooYoung(in DateTimeOffset published, in DateTimeOffset cutoff)
    {
        // A version published exactly MinAge ago is old enough
        return published > cutoff;
    }

    public bool IsHiddenSeverity(VulnerabilitySeverity severity)
    {
        return severity >= this._config.MinVulnerabilitySeverity;
    }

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
