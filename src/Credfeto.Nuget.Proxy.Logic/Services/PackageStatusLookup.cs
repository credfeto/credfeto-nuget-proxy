using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using Credfeto.Nuget.Proxy.Logic.Services.LoggingExtensions;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Credfeto.Nuget.Proxy.Logic.Services;

public sealed class PackageStatusLookup : IPackageStatusLookup
{
    private static readonly IReadOnlyDictionary<string, PackageVersionStatus> NoStatus = new Dictionary<
        string,
        PackageVersionStatus
    >(StringComparer.OrdinalIgnoreCase);

    private readonly bool _enabled;
    private readonly IJsonDownloader _jsonDownloader;
    private readonly ILogger<PackageStatusLookup> _logger;
    private readonly string _upstreamPrefix;

    public PackageStatusLookup(
        IOptions<ProxyServerConfig> config,
        IJsonDownloader jsonDownloader,
        ILogger<PackageStatusLookup> logger
    )
    {
        ProxyServerConfig proxyConfig = config.Value;

        // Only nuget.org has a known registration layout carrying listed, deprecation and vulnerability data
        this._enabled = proxyConfig.IsNugetPublicServer;
        this._upstreamPrefix =
            proxyConfig.UpstreamUrls.Count == 0 ? string.Empty : proxyConfig.UpstreamUrls[0].TrimEnd('/') + "/";
        this._jsonDownloader = jsonDownloader;
        this._logger = logger;
    }

    public async ValueTask<IReadOnlyDictionary<string, PackageVersionStatus>> LookupAsync(
        string packageId,
        IReadOnlyList<string> versions,
        CancellationToken cancellationToken
    )
    {
        // An id that is not well-formed is never used to build an upstream path
        if (!this._enabled || versions.Count == 0 || !VersionListingPaths.IsPackageId(packageId))
        {
            return NoStatus;
        }

        IReadOnlyList<JsonObject>? catalogEntries = await this.LoadCatalogEntriesAsync(
            packageId: packageId,
            cancellationToken: cancellationToken
        );

        if (catalogEntries is null)
        {
            return NoStatus;
        }

        Dictionary<string, PackageVersionStatus> statuses = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (string version in versions)
        {
            JsonObject? catalogEntry = FindCatalogEntry(catalogEntries: catalogEntries, version: version);

            // A version missing from the registration data has no entry, so it is recorded as unknown
            if (catalogEntry is not null)
            {
                statuses[version] = GetStatus(
                    version: version,
                    catalogEntry: catalogEntry,
                    catalogEntries: catalogEntries
                );
            }
        }

        return statuses;
    }

    private async ValueTask<IReadOnlyList<JsonObject>?> LoadCatalogEntriesAsync(
        string packageId,
        CancellationToken cancellationToken
    )
    {
        Uri indexUri = new(
            this._upstreamPrefix + "v3/registration5-gz-semver2/" + packageId.ToLowerInvariant() + "/index.json"
        );

        string? indexJson = await this.TryReadUpstreamAsync(requestUri: indexUri, cancellationToken: cancellationToken);

        if (indexJson is null || VersionListingJson.TryParseObject(indexJson)?["items"] is not JsonArray pages)
        {
            return null;
        }

        List<JsonObject> catalogEntries = [];

        foreach (JsonNode? page in pages)
        {
            JsonArray? leaves = page is JsonObject pageObject
                ? await this.GetLeavesAsync(page: pageObject, cancellationToken: cancellationToken)
                : null;

            // A page that cannot be read could hold the safe version, so partial data is not judged
            if (leaves is null)
            {
                return null;
            }

            catalogEntries.AddRange(
                leaves.OfType<JsonNode>().Select(RegistrationLeaf.GetCatalogEntry).OfType<JsonObject>()
            );
        }

        return catalogEntries;
    }

    private async ValueTask<JsonArray?> GetLeavesAsync(JsonObject page, CancellationToken cancellationToken)
    {
        if (page["items"] is JsonArray inline)
        {
            return inline;
        }

        Uri? pageUri = RegistrationLeaf.GetUpstreamPageUri(page: page, upstreamPrefix: this._upstreamPrefix);

        if (pageUri is null)
        {
            return null;
        }

        string? pageJson = await this.TryReadUpstreamAsync(requestUri: pageUri, cancellationToken: cancellationToken);

        return pageJson is null ? null : VersionListingJson.TryParseObject(pageJson)?["items"] as JsonArray;
    }

    private async ValueTask<string?> TryReadUpstreamAsync(Uri requestUri, CancellationToken cancellationToken)
    {
        try
        {
            JsonResponse response = await this._jsonDownloader.ReadUpstreamAsync(
                requestUri: requestUri,
                userAgent: null,
                useCache: true,
                cancellationToken: cancellationToken
            );

            return response.Json;
        }
        catch (HttpRequestException exception)
        {
            this._logger.StatusRegistrationDataUnavailable(upstream: requestUri, exception: exception);

            return null;
        }
    }

    private static JsonObject? FindCatalogEntry(IReadOnlyList<JsonObject> catalogEntries, string version)
    {
        string wanted = PackageVersionComparer.StripMetadata(version);

        // Served file names carry no build metadata, so versions are matched without it
        return catalogEntries.FirstOrDefault(catalogEntry =>
            GetVersion(catalogEntry) is { } candidate
            && StringComparer.OrdinalIgnoreCase.Equals(x: PackageVersionComparer.StripMetadata(candidate), y: wanted)
        );
    }

    private static PackageVersionStatus GetStatus(
        string version,
        JsonObject catalogEntry,
        IReadOnlyList<JsonObject> catalogEntries
    )
    {
        VulnerabilitySeverity[] severities = [.. RegistrationLeaf.GetSeverities(catalogEntry)];
        bool vulnerable = severities.Length != 0;

        return new(
            listed: !RegistrationLeaf.IsUnlisted(catalogEntry),
            deprecated: RegistrationLeaf.IsDeprecated(catalogEntry),
            vulnerable: vulnerable,
            severity: vulnerable ? severities.Max() : null,
            sameMajorSafeVersionAvailable: vulnerable
                ? HasSameMajorSafeVersion(version: version, catalogEntries: catalogEntries)
                : null
        );
    }

    private static bool HasSameMajorSafeVersion(string version, IReadOnlyList<JsonObject> catalogEntries)
    {
        int? major = GetMajor(version);

        return major is not null
            && catalogEntries.Any(candidate =>
                GetVersion(candidate) is { } candidateVersion
                && GetMajor(candidateVersion) == major
                && !PackageVersionComparer.IsPreRelease(candidateVersion)
                && !RegistrationLeaf.IsUnavailable(candidate)
                && !RegistrationLeaf.GetSeverities(candidate).Any()
            );
    }

    private static int? GetMajor(string version)
    {
        int end = version.IndexOfAny(['.', '-', '+']);
        string major = end < 0 ? version : version[..end];

        return int.TryParse(s: major, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, out int value)
            ? value
            : null;
    }

    private static string? GetVersion(JsonObject catalogEntry)
    {
        return VersionListingJson.GetString(catalogEntry["version"]);
    }
}
