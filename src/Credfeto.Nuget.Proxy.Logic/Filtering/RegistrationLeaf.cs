using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Credfeto.Nuget.Proxy.Models.Config;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

internal static class RegistrationLeaf
{
    public static JsonObject? GetCatalogEntry(JsonNode leaf)
    {
        return leaf is JsonObject leafObject ? leafObject["catalogEntry"] as JsonObject : null;
    }

    public static string? GetLeafVersion(JsonNode leaf)
    {
        return GetVersion(GetCatalogEntry(leaf));
    }

    public static string? GetVersion(JsonObject? catalogEntry)
    {
        return VersionListingJson.GetString(catalogEntry?["version"]);
    }

    public static bool IsUnlisted(JsonObject? catalogEntry)
    {
        // A missing or non-boolean listed flag means listed, as the registration schema defaults it to true
        return catalogEntry?["listed"] is JsonValue listed && listed.TryGetValue(out bool isListed) && !isListed;
    }

    public static bool IsDeprecated(JsonObject? catalogEntry)
    {
        return catalogEntry?["deprecation"] is JsonObject;
    }

    public static bool IsUnavailable(JsonObject? catalogEntry)
    {
        return IsUnlisted(catalogEntry) || IsDeprecated(catalogEntry);
    }

    public static DateTimeOffset? GetPublished(JsonObject? catalogEntry)
    {
        string? published = VersionListingJson.GetString(catalogEntry?["published"]);

        return
            published is not null
            && DateTimeOffset.TryParse(
                input: published,
                formatProvider: CultureInfo.InvariantCulture,
                styles: DateTimeStyles.AssumeUniversal,
                out DateTimeOffset value
            )
            ? value
            : null;
    }

    public static IEnumerable<VulnerabilitySeverity> GetSeverities(JsonObject? catalogEntry)
    {
        // A missing or unreadable vulnerabilities list means no known advisory
        return catalogEntry?["vulnerabilities"] is JsonArray advisories
            ? advisories.Select(GetSeverity).OfType<VulnerabilitySeverity>()
            : [];
    }

    public static Uri? GetUpstreamPageUri(JsonObject page, string upstreamPrefix)
    {
        string? id = VersionListingJson.GetString(page["@id"]);

        // Only pages on the configured upstream are fetched, so a crafted listing cannot point the proxy elsewhere
        if (
            id is null
            || !id.StartsWith(value: upstreamPrefix, comparisonType: StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(uriString: id, uriKind: UriKind.Absolute, out Uri? uri)
            || !IsHttp(uri)
        )
        {
            return null;
        }

        return uri;
    }

    private static bool IsHttp(Uri uri)
    {
        return StringComparer.Ordinal.Equals(x: uri.Scheme, y: Uri.UriSchemeHttps)
            || StringComparer.Ordinal.Equals(x: uri.Scheme, y: Uri.UriSchemeHttp);
    }

    private static VulnerabilitySeverity? GetSeverity(JsonNode? advisory)
    {
        int? code = advisory is JsonObject advisoryObject ? ReadSeverityCode(advisoryObject["severity"]) : null;

        return code is not null && Enum.IsDefined((VulnerabilitySeverity)code.Value)
            ? (VulnerabilitySeverity)code.Value
            : null;
    }

    private static int? ReadSeverityCode(JsonNode? severity)
    {
        if (severity is not JsonValue value)
        {
            return null;
        }

        // nuget.org sends the severity code as a string, but a numeric code is read the same way
        if (value.TryGetValue(out string? text))
        {
            return int.TryParse(s: text, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, out int code)
                ? code
                : null;
        }

        return value.TryGetValue(out int number) ? number : null;
    }
}
