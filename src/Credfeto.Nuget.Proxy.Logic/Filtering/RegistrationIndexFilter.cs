using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public sealed class RegistrationIndexFilter
{
    private readonly VersionFilter _filter;
    private readonly IJsonDownloader _jsonDownloader;
    private readonly string _upstreamPrefix;

    public RegistrationIndexFilter(VersionFilter filter, IJsonDownloader jsonDownloader, string upstreamBaseUrl)
    {
        this._filter = filter;
        this._jsonDownloader = jsonDownloader;
        this._upstreamPrefix = upstreamBaseUrl.TrimEnd('/') + "/";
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

        IReadOnlyList<LoadedRegistrationPage>? loaded = await this.LoadPagesAsync(
            pages: pages,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        if (loaded is null)
        {
            return null;
        }

        IReadOnlySet<string> allowed = this.SelectAllowed(loaded);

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

        // The versions a page may keep depend on every version of the package, so they come from the index
        JsonResponse indexResponse = await this._jsonDownloader.ReadUpstreamAsync(
            requestUri: indexUri,
            userAgent: userAgent,
            useCache: true,
            cancellationToken: cancellationToken
        );

        JsonObject? index = VersionListingJson.TryParseObject(indexResponse.Json);

        if (index?["items"] is not JsonArray pages)
        {
            return null;
        }

        IReadOnlyList<LoadedRegistrationPage>? loaded = await this.LoadPagesAsync(
            pages: pages,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        if (loaded is null)
        {
            return null;
        }

        IReadOnlySet<string> allowed = this.SelectAllowed(loaded);

        if (BuildPage(page: page, leaves: VersionListingJson.Detach(items), allowed: allowed) is null)
        {
            page["items"] = new JsonArray();
            page["count"] = 0;
        }

        return page.ToJsonString();
    }

    private IReadOnlySet<string> SelectAllowed(IReadOnlyList<LoadedRegistrationPage> loaded)
    {
        return this._filter.SelectAllowed(
            loaded.SelectMany(page => page.Leaves).Select(GetLeafVersion).OfType<string>()
        );
    }

    private async ValueTask<IReadOnlyList<LoadedRegistrationPage>?> LoadPagesAsync(
        JsonArray pages,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        if (!pages.All(page => page is JsonObject))
        {
            return null;
        }

        List<JsonObject> pageObjects = [.. pages.OfType<JsonObject>()];
        List<LoadedRegistrationPage> loaded = [];
        int candidates = 0;

        // Pages are in ascending version order, so walking down from the highest page can stop once enough
        // candidates are found: no lower page can hold a version that would make the cut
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
            candidates += detached.Select(GetLeafVersion).OfType<string>().Count(this._filter.IsCandidate);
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

        JsonResponse response = await this._jsonDownloader.ReadUpstreamAsync(
            requestUri: pageUri,
            userAgent: userAgent,
            useCache: true,
            cancellationToken: cancellationToken
        );

        return VersionListingJson.TryParseObject(response.Json)?["items"] as JsonArray;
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

    private static string? GetLeafVersion(JsonNode leaf)
    {
        return leaf is JsonObject leafObject && leafObject["catalogEntry"] is JsonObject catalogEntry
            ? VersionListingJson.GetString(catalogEntry["version"])
            : null;
    }
}
