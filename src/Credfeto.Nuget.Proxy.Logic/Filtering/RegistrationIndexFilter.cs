using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Logic.Filtering.LoggingExtensions;
using Credfeto.Nuget.Proxy.Models.Config;
using Microsoft.Extensions.Logging;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public sealed class RegistrationIndexFilter
{
    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly VersionFilter _filter;
    private readonly IJsonDownloader _jsonDownloader;
    private readonly ILogger _logger;
    private readonly string _upstreamPrefix;

    [SuppressMessage(
        category: "FunFair.CodeAnalysis",
        checkId: "FFS0024: ILogger parameters on leaf classes should not be ILogger but ILogger<T>",
        Justification = "Created by each transformer rather than resolved, so it logs through the transformer's logger"
    )]
    public RegistrationIndexFilter(
        VersionFilter filter,
        IJsonDownloader jsonDownloader,
        ICurrentTimeSource currentTimeSource,
        string upstreamBaseUrl,
        ILogger logger
    )
    {
        this._filter = filter;
        this._jsonDownloader = jsonDownloader;
        this._currentTimeSource = currentTimeSource;
        this._upstreamPrefix = upstreamBaseUrl.TrimEnd('/') + "/";
        this._logger = logger;
    }

    public async ValueTask<string?> FilterIndexAsync(
        string indexJson,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        JsonObject? index = VersionListingJson.TryParseObject(indexJson);

        if (index?["items"] is not JsonArray pages)
        {
            return null;
        }

        AgeLimit? ageLimit = this.GetAgeLimit();

        IReadOnlyList<LoadedRegistrationPage>? loaded = await this.LoadPagesAsync(
            pages: pages,
            ageLimit: ageLimit,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        if (loaded is null)
        {
            return null;
        }

        IReadOnlySet<string> allowed = this.SelectAllowed(loaded: loaded, ageLimit: ageLimit);
        this.LogHeldBack(leaves: AllLeaves(loaded), ageLimit: ageLimit);

        // Every surviving page carries its leaves inline, so a client reads the whole listing in one request
        JsonNode[] filteredPages =
        [
            .. loaded
                .Select(page => BuildPage(page: page.Page, leaves: page.Leaves, allowed: allowed))
                .OfType<JsonNode>(),
        ];

        index["count"] = filteredPages.Length;

        // Built through the JsonNode constructor: a JsonArray collection expression would call the generic
        // JsonArray.Add<T>, which is not trim/AOT safe
        index["items"] = new JsonArray(filteredPages);

        return index.ToJsonString();
    }

    public async ValueTask<string?> FilterPageAsync(
        string pageJson,
        Uri indexUri,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        JsonObject? page = VersionListingJson.TryParseObject(pageJson);

        if (page?["items"] is not JsonArray items)
        {
            return null;
        }

        AgeLimit? ageLimit = this.GetAgeLimit();

        // The versions a page may keep depend on every version of the package, so they come from the index
        IReadOnlyList<LoadedRegistrationPage>? loaded = await this.LoadIndexAsync(
            indexUri: indexUri,
            ageLimit: ageLimit,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        if (loaded is null)
        {
            return null;
        }

        IReadOnlySet<string> allowed = this.SelectAllowed(loaded: loaded, ageLimit: ageLimit);
        List<JsonNode> leaves = VersionListingJson.Detach(items);
        this.LogHeldBack(leaves: leaves, ageLimit: ageLimit);

        if (BuildPage(page: page, leaves: leaves, allowed: allowed) is null)
        {
            page["items"] = new JsonArray();
            page["count"] = 0;
        }

        return page.ToJsonString();
    }

    public async ValueTask<IReadOnlySet<string>?> GetHiddenVersionsAsync(
        Uri indexUri,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        AgeLimit? ageLimit = this.GetAgeLimit();

        IReadOnlyList<LoadedRegistrationPage>? loaded = await this.LoadIndexAsync(
            indexUri: indexUri,
            ageLimit: ageLimit,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        if (loaded is null)
        {
            return null;
        }

        HiddenVersionRules rules = this.GetHiddenVersionRules(loaded: loaded, ageLimit: ageLimit);

        List<JsonNode> hidden = [.. AllLeaves(loaded).Where(leaf => this.IsHidden(leaf: leaf, rules: rules))];

        this.LogHeldBack(leaves: hidden, ageLimit: ageLimit);

        // Flat container listings carry no build metadata, so versions are matched without it
        return hidden
            .Select(GetLeafVersion)
            .OfType<string>()
            .Select(PackageVersionComparer.StripMetadata)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private AgeLimit? GetAgeLimit()
    {
        if (!this._filter.HasMinAge)
        {
            return null;
        }

        // Sampled once per response so every version in it is judged against the same moment
        DateTimeOffset now = this._currentTimeSource.UtcNow();
        DateTimeOffset? cutoff = this._filter.GetPublishedCutoff(now);

        return cutoff is null ? null : new AgeLimit(Now: now, Cutoff: cutoff.Value);
    }

    private async ValueTask<IReadOnlyList<LoadedRegistrationPage>?> LoadIndexAsync(
        Uri indexUri,
        AgeLimit? ageLimit,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        string? indexJson = await this.TryReadUpstreamAsync(
            requestUri: indexUri,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        if (indexJson is null || VersionListingJson.TryParseObject(indexJson)?["items"] is not JsonArray pages)
        {
            return null;
        }

        return await this.LoadPagesAsync(
            pages: pages,
            ageLimit: ageLimit,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );
    }

    private IReadOnlySet<string> SelectAllowed(IReadOnlyList<LoadedRegistrationPage> loaded, AgeLimit? ageLimit)
    {
        HiddenVersionRules rules = this.GetHiddenVersionRules(loaded: loaded, ageLimit: ageLimit);

        return this._filter.SelectAllowed(this.EligibleVersions(leaves: AllLeaves(loaded), rules: rules));
    }

    private static IEnumerable<JsonNode> AllLeaves(IReadOnlyList<LoadedRegistrationPage> loaded)
    {
        return loaded.SelectMany(page => page.Leaves);
    }

    private HiddenVersionRules GetHiddenVersionRules(IReadOnlyList<LoadedRegistrationPage> loaded, AgeLimit? ageLimit)
    {
        return new(
            AgeLimit: ageLimit,
            NewestSafeStable: this.NewestSafeStable(leaves: AllLeaves(loaded), ageLimit: ageLimit, current: null)
        );
    }

    private IEnumerable<string> EligibleVersions(IEnumerable<JsonNode> leaves, HiddenVersionRules rules)
    {
        return leaves.Where(leaf => !this.IsHidden(leaf: leaf, rules: rules)).Select(GetLeafVersion).OfType<string>();
    }

    private string? NewestSafeStable(IEnumerable<JsonNode> leaves, AgeLimit? ageLimit, string? current)
    {
        if (!this._filter.HideVulnerable)
        {
            return null;
        }

        // A vulnerable version is only hidden in favour of a version a client can actually restore instead, so the
        // replacement must itself be served: listed, not deprecated, old enough and not a pre-release
        string? newest = leaves
            .Where(leaf =>
                !IsUnavailable(GetCatalogEntry(leaf))
                && !IsTooYoung(leaf: leaf, ageLimit: ageLimit)
                && !this.IsVulnerable(leaf)
            )
            .Select(GetLeafVersion)
            .OfType<string>()
            .Where(version => !PackageVersionComparer.IsPreRelease(version))
            .Max(PackageVersionComparer.Instance);

        return current is null || PackageVersionComparer.Instance.Compare(x: newest, y: current) > 0 ? newest : current;
    }

    private async ValueTask<IReadOnlyList<LoadedRegistrationPage>?> LoadPagesAsync(
        JsonArray pages,
        AgeLimit? ageLimit,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        List<JsonObject> pageObjects = [.. pages.OfType<JsonObject>()];

        if (pageObjects.Count != pages.Count)
        {
            return null;
        }

        List<LoadedRegistrationPage> loaded = [];
        int candidates = 0;
        string? newestSafeStable = null;

        // Pages are in ascending version order, so walking down from the highest page can stop once enough
        // candidates are found: no lower page can hold a version that would make the cut. Hidden versions
        // (unlisted, deprecated, too young to serve or vulnerable with a newer safe version) are not candidates, so
        // a page of only those does not stop the walk. Every version newer than a page's leaves is on that page or
        // one already walked, so the newest safe version seen so far is enough to judge that page's leaves.
        for (int index = pageObjects.Count - 1; index >= 0 && !this._filter.HasEnough(candidates); --index)
        {
            JsonObject page = pageObjects[index];
            JsonArray? leaves = await this.GetLeavesAsync(
                page: page,
                userAgent: userAgent,
                cancellationToken: cancellationToken
            );

            if (leaves is null)
            {
                return null;
            }

            List<JsonNode> detached = VersionListingJson.Detach(leaves);
            newestSafeStable = this.NewestSafeStable(leaves: detached, ageLimit: ageLimit, current: newestSafeStable);
            HiddenVersionRules rules = new(AgeLimit: ageLimit, NewestSafeStable: newestSafeStable);
            candidates += this.EligibleVersions(leaves: detached, rules: rules).Count(this._filter.IsCandidate);
            loaded.Add(new(Page: page, Leaves: detached));
        }

        pages.Clear();
        loaded.Reverse();

        return loaded;
    }

    private async ValueTask<JsonArray?> GetLeavesAsync(
        JsonObject page,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        if (page["items"] is JsonArray inline)
        {
            return inline;
        }

        Uri? pageUri = this.GetUpstreamPageUri(page);

        if (pageUri is null)
        {
            return null;
        }

        string? pageJson = await this.TryReadUpstreamAsync(
            requestUri: pageUri,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        return pageJson is null ? null : VersionListingJson.TryParseObject(pageJson)?["items"] as JsonArray;
    }

    private async ValueTask<string?> TryReadUpstreamAsync(
        Uri requestUri,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        try
        {
            JsonResponse response = await this._jsonDownloader.ReadUpstreamAsync(
                requestUri: requestUri,
                userAgent: userAgent,
                useCache: true,
                cancellationToken: cancellationToken
            );

            return response.Json;
        }
        catch (HttpRequestException exception)
        {
            // Hiding versions always applies, so registration data that cannot be read leaves the listing as
            // upstream sent it rather than failing the request
            this._logger.RegistrationDataUnavailable(upstream: requestUri, exception: exception);

            return null;
        }
    }

    private Uri? GetUpstreamPageUri(JsonObject page)
    {
        string? id = VersionListingJson.GetString(page["@id"]);

        // Only pages on the configured upstream are fetched, so a crafted listing cannot point the proxy elsewhere
        if (
            id is null
            || !id.StartsWith(value: this._upstreamPrefix, comparisonType: StringComparison.OrdinalIgnoreCase)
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

    private void LogHeldBack(IEnumerable<JsonNode> leaves, AgeLimit? ageLimit)
    {
        if (ageLimit is null || !this._logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        AgeLimit limit = ageLimit.Value;

        foreach (JsonNode leaf in leaves)
        {
            this.LogIfHeldBack(leaf: leaf, ageLimit: limit);
        }
    }

    private void LogIfHeldBack(JsonNode leaf, in AgeLimit ageLimit)
    {
        JsonObject? catalogEntry = GetCatalogEntry(leaf);
        DateTimeOffset? published = GetPublished(catalogEntry);
        string? version = VersionListingJson.GetString(catalogEntry?["version"]);

        if (version is null || published is null || !VersionFilter.IsTooYoung(published.Value, ageLimit.Cutoff))
        {
            return;
        }

        this._logger.VersionHeldBackByAge(
            packageId: VersionListingJson.GetString(catalogEntry?["id"]) ?? "unknown",
            version: version,
            age: ageLimit.Now - published.Value,
            minAge: this._filter.MinAge
        );
    }

    private static JsonObject? BuildPage(JsonObject page, IReadOnlyList<JsonNode> leaves, IReadOnlySet<string> allowed)
    {
        List<JsonNode> kept = [.. leaves.Where(leaf => IsKept(leaf: leaf, allowed: allowed))];

        if (kept.Count == 0)
        {
            return null;
        }

        List<string> versions = [.. kept.Select(GetLeafVersion).OfType<string>()];

        page["count"] = kept.Count;

        if (versions.Count != 0)
        {
            page["lower"] = versions.Min(PackageVersionComparer.Instance);
            page["upper"] = versions.Max(PackageVersionComparer.Instance);
        }

        page["items"] = new JsonArray([.. kept]);

        return page;
    }

    private static bool IsKept(JsonNode leaf, IReadOnlySet<string> allowed)
    {
        string? version = GetLeafVersion(leaf);

        // A leaf without a version cannot be judged, so it is left as upstream sent it
        return version is null || allowed.Contains(version);
    }

    private bool IsHidden(JsonNode leaf, in HiddenVersionRules rules)
    {
        return IsUnavailable(GetCatalogEntry(leaf))
            || IsTooYoung(leaf: leaf, ageLimit: rules.AgeLimit)
            || this.IsSuperseded(leaf: leaf, newestSafeStable: rules.NewestSafeStable);
    }

    private bool IsSuperseded(JsonNode leaf, string? newestSafeStable)
    {
        if (newestSafeStable is null)
        {
            return false;
        }

        string? version = GetLeafVersion(leaf);

        // Only a newer safe version replaces a vulnerable one, so the newest vulnerable versions stay listed when
        // nothing safe follows them and a listing is never emptied by this rule
        return version is not null
            && PackageVersionComparer.Instance.Compare(x: newestSafeStable, y: version) > 0
            && this.IsVulnerable(leaf);
    }

    private bool IsVulnerable(JsonNode leaf)
    {
        // A missing or unreadable vulnerabilities list means no known advisory, so the version is left listed
        return GetCatalogEntry(leaf)?["vulnerabilities"] is JsonArray advisories
            && advisories.Any(advisory =>
                GetSeverity(advisory) is { } severity && this._filter.IsHiddenSeverity(severity)
            );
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

    private static bool IsUnavailable(JsonObject? catalogEntry)
    {
        // A missing or non-boolean listed flag means listed, as the registration schema defaults it to true
        bool unlisted =
            catalogEntry?["listed"] is JsonValue listed && listed.TryGetValue(out bool isListed) && !isListed;

        return unlisted || catalogEntry?["deprecation"] is JsonObject;
    }

    private static bool IsTooYoung(JsonNode leaf, AgeLimit? ageLimit)
    {
        if (ageLimit is null)
        {
            return false;
        }

        DateTimeOffset? published = GetPublished(GetCatalogEntry(leaf));

        // A leaf without a readable publish date cannot be judged, so it is left as upstream sent it
        return published is not null && VersionFilter.IsTooYoung(published.Value, ageLimit.Value.Cutoff);
    }

    private static DateTimeOffset? GetPublished(JsonObject? catalogEntry)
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

    private static string? GetLeafVersion(JsonNode leaf)
    {
        return VersionListingJson.GetString(GetCatalogEntry(leaf)?["version"]);
    }

    private static JsonObject? GetCatalogEntry(JsonNode leaf)
    {
        return leaf is JsonObject leafObject ? leafObject["catalogEntry"] as JsonObject : null;
    }
}
