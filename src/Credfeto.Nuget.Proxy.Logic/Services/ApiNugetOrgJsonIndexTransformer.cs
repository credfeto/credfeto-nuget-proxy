using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Extensions;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AppJsonContexts = Credfeto.Nuget.Proxy.Models.Models.AppJsonContexts;

namespace Credfeto.Nuget.Proxy.Logic.Services;

public sealed class ApiNugetOrgJsonIndexTransformer : JsonIndexTransformerBase, IJsonTransformer
{
    private static readonly IReadOnlyList<string> NeededResources =
    [
        "Catalog/3.0.0",
        "PackageBaseAddress/3.0.0",
        "ReadmeUriTemplate/6.13.0",
        "RegistrationsBaseUrl",
        "RegistrationsBaseUrl/3.4.0",
        "RegistrationsBaseUrl/3.6.0",
        "RegistrationsBaseUrl/Versioned",
        "RepositorySignatures/4.7.0",
        "RepositorySignatures/5.0.0",
        "SearchAutocompleteService/3.0.0-beta",
        "SearchQueryService/3.0.0-beta",
        "VulnerabilityInfo/6.7.0",
    ];

    private const string AZURE_SEARCH_UPSTREAM_URL = "https://azuresearch-ussc.nuget.org";

    private static readonly string CleanedAzureSearchUpstream = new Uri(AZURE_SEARCH_UPSTREAM_URL).CleanUri();

    private static readonly IReadOnlyList<string> CleanedUpstreamUrls =
    [
        new Uri("https://api.nuget.org").CleanUri(),
        CleanedAzureSearchUpstream,
    ];

    public ApiNugetOrgJsonIndexTransformer(
        IOptions<ProxyServerConfig> config,
        IJsonDownloader jsonDownloader,
        ICurrentTimeSource currentTimeSource,
        IStatsRecorder statsRecorder,
        ILogger<ApiNugetOrgJsonIndexTransformer> logger
    )
        : base(
            config: config,
            jsonDownloader: jsonDownloader,
            currentTimeSource: currentTimeSource,
            statsRecorder: statsRecorder,
            indexReplacement: true,
            logger: logger
        ) { }

    protected override async ValueTask<(bool Match, JsonResult? Result)> DoIndexReplacementAsync(
        string path,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        if (StringComparer.OrdinalIgnoreCase.Equals(x: path, y: "/v3/index.json"))
        {
            JsonResult? result = await this.GetJsonFromUpstreamWithReplacementsAsync(
                path: path,
                queryString: string.Empty,
                userAgent: userAgent,
                transformer: this.ReplaceIndex,
                cancellationToken: cancellationToken
            );

            return (Match: true, Result: result);
        }

        return NoMatch;
    }

    private string ReplaceIndex(string json)
    {
        NugetResources data = JsonSerializer.Deserialize<NugetResources>(
            json: json,
            jsonTypeInfo: AppJsonContexts.Default.NugetResources
        ) ?? throw new JsonException("Invalid json");

        NugetResources resources = new(
            version: data.Version,
            [.. data.Resources.Where(IsNeeded).Select(this.RewriteResource)]
        );

        return JsonSerializer.Serialize(value: resources, jsonTypeInfo: AppJsonContexts.Default.NugetResources);
    }

    private static bool IsNeeded(NugetResource resource)
    {
        return NeededResources.Contains(value: resource.Type, comparer: StringComparer.Ordinal);
    }

    [SuppressMessage(category: "SonarAnalyzer.CSharp", checkId: "S3267: Use Linq", Justification = "Not Here")]
    private NugetResource RewriteResource(NugetResource resource)
    {
        foreach (string cleanedUpstreamUrl in CleanedUpstreamUrls)
        {
            if (resource.Id.StartsWith(cleanedUpstreamUrl, comparisonType: StringComparison.OrdinalIgnoreCase))
            {
                return new(
                    this.Config.PublicUrl.CleanUri() + resource.Id[cleanedUpstreamUrl.Length..],
                    type: resource.Type,
                    comment: resource.Comment
                );
            }
        }

        return resource;
    }

    protected override Uri GetRequestUri(string path, string queryString)
    {
        // Search/autocomplete requests are served from the azuresearch upstream rather than UpstreamUrls[0].
        return SearchAutocompletePaths.Paths.Contains(path)
            ? BuildUri(upstreamBase: CleanedAzureSearchUpstream, path: path, queryString: queryString)
            : base.GetRequestUri(path: path, queryString: queryString);
    }

    protected override string? GetRegistrationIndexPath(string flatContainerIndexPath)
    {
        string? packageId = VersionListingPaths.FlatContainerPackageId(flatContainerIndexPath);

        // The SemVer 2.0.0 hive lists every version the flat container does, with each one's publish date
        return packageId is null
            ? null
            : "/v3/registration5-gz-semver2/" + packageId.ToLowerInvariant() + "/index.json";
    }

    public bool IsNuget => true;
}
