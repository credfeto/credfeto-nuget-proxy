using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Extensions;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using Credfeto.Nuget.Proxy.Logic.Services.LoggingExtensions;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Credfeto.Nuget.Proxy.Logic.Services;

public abstract class JsonIndexTransformerBase
{
    // nuget.org serves the vulnerability index under /v3/vulnerabilities/ and its data pages under /v3-vulnerabilities/
    private static readonly string[] VulnerabilityPathPrefixes = ["/v3/vulnerabilities/", "/v3-vulnerabilities/"];

    private readonly IJsonDownloader _jsonDownloader;
    private readonly bool _indexReplacement;
    private readonly ILogger _logger;
    private readonly string _upstreamBaseUrl;
    private readonly ListingFilters _filters;
    private readonly ListingFilters _minAgeExemptFilters;
    private readonly IStatsRecorder _statsRecorder;

    protected JsonIndexTransformerBase(
        IOptions<ProxyServerConfig> config,
        IJsonDownloader jsonDownloader,
        ICurrentTimeSource currentTimeSource,
        IStatsRecorder statsRecorder,
        bool indexReplacement,
        ILogger logger
    )
    {
        this.Config = config.Value;
        this._jsonDownloader = jsonDownloader;
        this._statsRecorder = statsRecorder;
        this._indexReplacement = indexReplacement;
        this._logger = logger;
        this._upstreamBaseUrl = CleanUpstreamUrl(this.Config.UpstreamUrls[0]);

        VersionFilter versionFilter = new(this.Config.Filtering);
        this._filters = this.CreateFilters(
            versionFilter: versionFilter,
            jsonDownloader: jsonDownloader,
            currentTimeSource: currentTimeSource
        );
        this._minAgeExemptFilters = this.CreateFilters(
            versionFilter: versionFilter.WithoutMinAge(),
            jsonDownloader: jsonDownloader,
            currentTimeSource: currentTimeSource
        );
    }

    private ListingFilters CreateFilters(
        VersionFilter versionFilter,
        IJsonDownloader jsonDownloader,
        ICurrentTimeSource currentTimeSource
    )
    {
        return new(
            Version: versionFilter,
            Registration: new(
                filter: versionFilter,
                jsonDownloader: jsonDownloader,
                currentTimeSource: currentTimeSource,
                upstreamBaseUrl: this._upstreamBaseUrl,
                logger: this._logger
            )
        );
    }

    protected ProxyServerConfig Config { get; }

    public async ValueTask<JsonResult?> GetFromUpstreamAsync(
        string path,
        ProductInfoHeaderValue? userAgent,
        string queryString,
        CancellationToken cancellationToken
    )
    {
        if (this._indexReplacement)
        {
            (bool match, JsonResult? result) = await this.DoIndexReplacementAsync(
                path,
                userAgent: userAgent,
                cancellationToken
            );

            if (match)
            {
                return result;
            }
        }

        VersionListingKind kind = GetVersionListingKind(path: path, queryString: queryString);

        if (kind != VersionListingKind.NONE)
        {
            ListingFilters filters = this.GetListingFilters(path);

            if (this.ShouldFilter(path: path, kind: kind, versionFilter: filters.Version))
            {
                return await this.GetFilteredVersionListingAsync(
                    path: path,
                    kind: kind,
                    filters: filters,
                    userAgent: userAgent,
                    cancellationToken: cancellationToken
                );
            }
        }

        return await this.GetJsonFromUpstreamWithReplacementsAsync(
            path: path,
            queryString: queryString,
            userAgent: userAgent,
            transformer: this.ReplaceUrls,
            cancellationToken: cancellationToken
        );
    }

    [SuppressMessage(
        "Roslynator.Analyzers",
        "RCS1231: Make ref read-only",
        Justification = "Derived classes need it without in"
    )]
    protected virtual ValueTask<(bool Match, JsonResult? Result)> DoIndexReplacementAsync(
        string path,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        return ValueTask.FromResult(NoMatch);
    }

    protected static (bool Match, JsonResult? Result) NoMatch { get; } = (Match: false, Result: null);

    protected async ValueTask<JsonResult?> GetJsonFromUpstreamWithReplacementsAsync(
        string path,
        string queryString,
        ProductInfoHeaderValue? userAgent,
        Func<string, string> transformer,
        CancellationToken cancellationToken
    )
    {
        Uri requestUri = this.GetRequestUri(path: path, queryString: queryString);

        JsonResponse response = await this._jsonDownloader.ReadUpstreamAsync(
            requestUri: requestUri,
            userAgent: userAgent,
            useCache: string.IsNullOrEmpty(queryString),
            cancellationToken: cancellationToken
        );

        string json = transformer(response.Json);

        this._logger.UpstreamJsonOk(upstream: requestUri, statusCode: HttpStatusCode.OK, length: json.Length);

        return new(Json: json, this.GetJsonCacheMaxAge(path), ETag: response.ETag);
    }

    private static VersionListingKind GetVersionListingKind(string path, string queryString)
    {
        return string.IsNullOrEmpty(queryString) ? VersionListingPaths.Classify(path) : VersionListingKind.NONE;
    }

    private bool ShouldFilter(string path, VersionListingKind kind, VersionFilter versionFilter)
    {
        // Unlisted and deprecated versions are always hidden, but a flat container listing only learns which they
        // are from a registration index: without one, it is filtered only when the settings ask for it
        return kind != VersionListingKind.FLAT_CONTAINER_INDEX
            || versionFilter.IsEnabled
            || this.GetRegistrationIndexPath(path) is not null;
    }

    private ListingFilters GetListingFilters(string path)
    {
        string? packageId = VersionListingPaths.ListingPackageId(path);

        return packageId is not null && this._filters.Version.IsMinAgeExempt(packageId)
            ? this._minAgeExemptFilters
            : this._filters;
    }

    private async ValueTask<JsonResult?> GetFilteredVersionListingAsync(
        string path,
        VersionListingKind kind,
        ListingFilters filters,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        Uri requestUri = this.GetRequestUri(path: path, queryString: string.Empty);

        JsonResponse response = await this._jsonDownloader.ReadUpstreamAsync(
            requestUri: requestUri,
            userAgent: userAgent,
            useCache: true,
            cancellationToken: cancellationToken
        );

        // Filtering runs on the upstream JSON so page links still point upstream and can be fetched
        string? filtered = await this.FilterVersionListingAsync(
            path: path,
            kind: kind,
            filters: filters,
            json: response.Json,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        if (filtered is null)
        {
            this._logger.VersionListingNotFiltered(upstream: requestUri, kind: kind);
            string unfiltered = this.ReplaceUrls(response.Json);

            return new(Json: unfiltered, this.GetJsonCacheMaxAge(path), ETag: response.ETag);
        }

        this.RecordFiltered(path: path, kind: kind, original: response.Json, filtered: filtered);

        string json = this.ReplaceUrls(filtered);

        this._logger.FilteredVersionListing(
            upstream: requestUri,
            kind: kind,
            originalLength: response.Json.Length,
            filteredLength: json.Length
        );

        return new(Json: json, this.GetJsonCacheMaxAge(path), ETag: JsonHash.Compute(json));
    }

    private void RecordFiltered(string path, VersionListingKind kind, string original, string filtered)
    {
        // Counting parses both listings, so skip it entirely when nothing would record the result
        if (!this._statsRecorder.Enabled)
        {
            return;
        }

        string? packageId = VersionListingPaths.ListingPackageId(path);

        if (packageId is null || !VersionListingPaths.IsPackageId(packageId))
        {
            return;
        }

        int? before = VersionListingCounter.Count(kind: kind, json: original);
        int? after = VersionListingCounter.Count(kind: kind, json: filtered);

        if (before is null || after is null)
        {
            return;
        }

        this._statsRecorder.RecordFiltered(packageId: packageId, versionsRemoved: before.Value - after.Value);
    }

    private ValueTask<string?> FilterVersionListingAsync(
        string path,
        VersionListingKind kind,
        in ListingFilters filters,
        string json,
        ProductInfoHeaderValue? userAgent,
        in CancellationToken cancellationToken
    )
    {
        return kind switch
        {
            VersionListingKind.FLAT_CONTAINER_INDEX => this.FilterFlatContainerIndexAsync(
                path: path,
                filters: filters,
                json: json,
                userAgent: userAgent,
                cancellationToken: cancellationToken
            ),
            VersionListingKind.REGISTRATION_INDEX => filters.Registration.FilterIndexAsync(
                indexJson: json,
                userAgent: userAgent,
                cancellationToken: cancellationToken
            ),
            _ => this.FilterRegistrationPageAsync(
                path: path,
                registrationFilter: filters.Registration,
                json: json,
                userAgent: userAgent,
                cancellationToken: cancellationToken
            ),
        };
    }

    private async ValueTask<string?> FilterFlatContainerIndexAsync(
        string path,
        ListingFilters filters,
        string json,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        IReadOnlySet<string>? hidden = await this.GetHiddenFlatContainerVersionsAsync(
            path: path,
            filters: filters,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        return hidden is null
            ? null
            : FlatContainerIndexFilter.Filter(json: json, filter: filters.Version, hidden: hidden);
    }

    private ValueTask<IReadOnlySet<string>?> GetHiddenFlatContainerVersionsAsync(
        string path,
        in ListingFilters filters,
        ProductInfoHeaderValue? userAgent,
        in CancellationToken cancellationToken
    )
    {
        // Flat container listings carry no publish dates, listing status or vulnerabilities, so these come from the
        // package's registration index
        string? registrationIndexPath = this.GetRegistrationIndexPath(path);

        if (registrationIndexPath is null)
        {
            return ValueTask.FromResult<IReadOnlySet<string>?>(FrozenSet<string>.Empty);
        }

        return filters.Registration.GetHiddenVersionsAsync(
            indexUri: this.GetRequestUri(path: registrationIndexPath, queryString: string.Empty),
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );
    }

    protected virtual string? GetRegistrationIndexPath(string flatContainerIndexPath)
    {
        // Only upstreams with a known registration layout can supply the status of flat container versions
        return null;
    }

    private ValueTask<string?> FilterRegistrationPageAsync(
        string path,
        RegistrationIndexFilter registrationFilter,
        string json,
        ProductInfoHeaderValue? userAgent,
        in CancellationToken cancellationToken
    )
    {
        return registrationFilter.FilterPageAsync(
            pageJson: json,
            indexUri: this.GetRequestUri(
                path: VersionListingPaths.RegistrationIndexPathForPage(path),
                queryString: string.Empty
            ),
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );
    }

    protected virtual Uri GetRequestUri(string path, string queryString)
    {
        return BuildUri(upstreamBase: this._upstreamBaseUrl, path: path, queryString: queryString);
    }

    protected static Uri BuildUri(string upstreamBase, string path, string queryString)
    {
        return new(upstreamBase + path + queryString);
    }

    protected string ReplaceUrls(string json)
    {
        return this.Config.UpstreamUrls.Aggregate(seed: json, func: this.ReplaceOneUrl);
    }

    private string ReplaceOneUrl(string current, string uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
        {
            this._logger.StrippingMissingReplacementUrls();
            this._logger.ReplacementUrls(this.BuildReplacementUrlsStatus());

            return current;
        }

        string from = CleanUpstreamUrl(uri);
        string to = this.CleanPublicUri();

        string result = current.Replace(from, to, comparisonType: StringComparison.Ordinal);

        if (!StringComparer.Ordinal.Equals(result, current))
        {
            this._logger.LogUriReplace(from, to);
        }

        return result;
    }

    private string BuildReplacementUrlsStatus()
    {
        StringBuilder builder = new();

        for (int index = 0; index < this.Config.UpstreamUrls.Count; ++index)
        {
            builder = builder
                .Append(index)
                .Append(" ==> (")
                .Append((object?)this.Config.UpstreamUrls[index])
                .Append(')')
                .Append(' ');
        }

        return builder.ToString().TrimEnd(' ');
    }

    private static string CleanUpstreamUrl(string uri)
    {
        return new Uri(uri).CleanUri();
    }

    private string CleanPublicUri()
    {
        return this.Config.PublicUrl.CleanUri();
    }

    private int GetJsonCacheMaxAge(string path)
    {
        return IsVulnerabilityPath(path) ? this.Config.JsonMaxAgeSeconds * 10 : this.Config.JsonMaxAgeSeconds;
    }

    private static bool IsVulnerabilityPath(string path)
    {
        return VulnerabilityPathPrefixes.Any(prefix =>
            path.StartsWith(prefix, comparisonType: StringComparison.OrdinalIgnoreCase)
        );
    }

    [DebuggerDisplay("MinAge: {Version.MinAge}")]
    private readonly record struct ListingFilters(VersionFilter Version, RegistrationIndexFilter Registration);
}
