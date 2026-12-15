using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

internal sealed class RegistrationPageReader
{
    private readonly IJsonDownloader _jsonDownloader;
    private readonly Action<Uri, HttpRequestException> _onUnavailable;
    private readonly string _upstreamPrefix;

    public RegistrationPageReader(
        IJsonDownloader jsonDownloader,
        string upstreamPrefix,
        Action<Uri, HttpRequestException> onUnavailable
    )
    {
        this._jsonDownloader = jsonDownloader;
        this._upstreamPrefix = upstreamPrefix;
        this._onUnavailable = onUnavailable;
    }

    public async ValueTask<JsonArray?> GetLeavesAsync(
        JsonObject page,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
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

        string? pageJson = await this.TryReadUpstreamAsync(
            requestUri: pageUri,
            userAgent: userAgent,
            cancellationToken: cancellationToken
        );

        return pageJson is null ? null : VersionListingJson.TryParseObject(pageJson)?["items"] as JsonArray;
    }

    public async ValueTask<string?> TryReadUpstreamAsync(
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
            // Registration data that cannot be read is reported to the caller, which decides what it means
            this._onUnavailable(arg1: requestUri, arg2: exception);

            return null;
        }
    }
}
