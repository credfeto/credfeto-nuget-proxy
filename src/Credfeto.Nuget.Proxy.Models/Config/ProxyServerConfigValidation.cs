using System;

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
