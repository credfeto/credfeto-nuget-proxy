using System;
using System.IO;

namespace Credfeto.Nuget.Proxy.Models.Config;

public static class ProxyServerConfigValidation
{
    public const string PlaceholderPublicUrl = "https://example.com";

    public static bool HasUpstreamUrls(ProxyServerConfig config)
    {
        return config.UpstreamUrls.Count != 0;
    }

    public static bool UpstreamUrlsAreAbsolute(ProxyServerConfig config)
    {
        return config.UpstreamUrls.TrueForAll(IsAbsoluteUri);
    }

    public static bool PublicUrlIsAbsolute(ProxyServerConfig config)
    {
        return IsAbsoluteHttpUri(config.PublicUrl);
    }

    public static bool MaxVersionsIsNotNegative(ProxyServerConfig config)
    {
        return config.Filtering.MaxVersions >= 0;
    }

    public static bool MinAgeIsNotNegative(ProxyServerConfig config)
    {
        return config.Filtering.MinAge >= TimeSpan.Zero;
    }

    public static bool MinAgeExemptEntriesAreValid(ProxyServerConfig config)
    {
        return config.Filtering.MinAgeExempt.TrueForAll(IsValidMinAgeExemptEntry);
    }

    public static bool MinVulnerabilitySeverityIsDefined(ProxyServerConfig config)
    {
        return Enum.IsDefined(config.Filtering.MinVulnerabilitySeverity);
    }

    public static bool StatsPathIsValid(ProxyServerConfig config)
    {
        if (!config.Stats.Enabled)
        {
            return true;
        }

        string? statsPath = TryGetFullPath(config.Stats.Path);

        // Stats live apart from the caches, so clearing the package or metadata cache never removes them
        return statsPath is not null
            && !Overlaps(statsPath: statsPath, cachePath: config.Metadata)
            && !Overlaps(statsPath: statsPath, cachePath: config.Packages);
    }

    private static bool Overlaps(string statsPath, string cachePath)
    {
        string? cacheFullPath = TryGetFullPath(cachePath);

        return cacheFullPath is not null
            && (
                IsSameOrInside(path: statsPath, root: cacheFullPath)
                || IsSameOrInside(path: cacheFullPath, root: statsPath)
            );
    }

    private static bool IsSameOrInside(string path, string root)
    {
        // A file system root such as "/" already ends in a separator, so appending another would never match
        string prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;

        return StringComparer.Ordinal.Equals(x: path, y: root)
            || path.StartsWith(value: prefix, comparisonType: StringComparison.Ordinal);
    }

    private static string? TryGetFullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (ArgumentException)
        {
            // A path containing a null character cannot be resolved
            return null;
        }
    }

    public static bool IsPlaceholderPublicUrl(ProxyServerConfig config)
    {
        return config.PublicUrl == new Uri(PlaceholderPublicUrl);
    }

    private static bool IsValidMinAgeExemptEntry(string? entry)
    {
        if (string.IsNullOrWhiteSpace(entry))
        {
            return false;
        }

        // A wildcard is only allowed as a trailing ".*" after a non-empty prefix, so "*" and "Name*" are rejected
        int wildcard = entry.IndexOf('*', StringComparison.Ordinal);

        return wildcard < 0 || wildcard == entry.Length - 1 && wildcard >= 2 && entry[wildcard - 1] == '.';
    }

    private static bool IsAbsoluteUri(string value)
    {
        return Uri.TryCreate(uriString: value, uriKind: UriKind.Absolute, out Uri? uri) && IsHttpScheme(uri);
    }

    private static bool IsAbsoluteHttpUri(Uri uri)
    {
        // Scheme throws for a relative Uri, so IsAbsoluteUri must be checked first
        return uri.IsAbsoluteUri && IsHttpScheme(uri);
    }

    private static bool IsHttpScheme(Uri uri)
    {
        return StringComparer.Ordinal.Equals(x: uri.Scheme, y: Uri.UriSchemeHttps)
            || StringComparer.Ordinal.Equals(x: uri.Scheme, y: Uri.UriSchemeHttp);
    }
}
