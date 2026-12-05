using System;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Logic.Services;
using Credfeto.Nuget.Proxy.Models.Config;
using FunFair.Test.Common;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Services;

public sealed class VersionFilteringTransformerTests : LoggingTestBase
{
    private const string UPSTREAM = "https://api.nuget.org";
    private const string PUBLIC = "https://nuget.example.org";
    private const string UPSTREAM_ETAG = "\"upstream\"";
    private const string FLAT_PATH = "/v3-flatcontainer/example/index.json";
    private const string REGISTRATION_PATH = "/v3/registration5-gz-semver2/example";
    private const string INDEX_PATH = REGISTRATION_PATH + "/index.json";
    private const string PAGE_PATH = REGISTRATION_PATH + "/page/1.0.0/2.0.0.json";

    // Deliberately odd whitespace, which only survives when the response is passed through untouched
    private const string FLAT_JSON =
        """{ "versions" : [ "1.0.0", "2.0.0-beta", "2.0.0" ], "source": "https://api.nuget.org/x" }""";

    private const string LEAF_ONE =
        """{"@id":"https://api.nuget.org/v3/registration5-gz-semver2/example/1.0.0.json","catalogEntry":{"version":"1.0.0"}}""";

    private const string LEAF_TWO_BETA =
        """{"@id":"https://api.nuget.org/v3/registration5-gz-semver2/example/2.0.0-beta.json","catalogEntry":{"version":"2.0.0-beta"}}""";

    private const string LEAF_TWO =
        """{"@id":"https://api.nuget.org/v3/registration5-gz-semver2/example/2.0.0.json","catalogEntry":{"version":"2.0.0"}}""";

    private const string INLINE_INDEX_JSON =
        "{\"count\":1,\"items\":[{\"@id\":\"https://api.nuget.org/v3/registration5-gz-semver2/example/index.json#page/1.0.0/2.0.0\",\"count\":3,\"items\":["
        + LEAF_ONE
        + ","
        + LEAF_TWO_BETA
        + ","
        + LEAF_TWO
        + "],\"lower\":\"1.0.0\",\"upper\":\"2.0.0\"}]}";

    private const string REMOTE_INDEX_JSON =
        """{"count":1,"items":[{"@id":"https://api.nuget.org/v3/registration5-gz-semver2/example/page/1.0.0/2.0.0.json","count":3,"lower":"1.0.0","upper":"2.0.0"}]}""";

    private const string PAGE_JSON =
        "{\"@id\":\"https://api.nuget.org/v3/registration5-gz-semver2/example/page/1.0.0/2.0.0.json\",\"count\":3,\"items\":["
        + LEAF_ONE
        + ","
        + LEAF_TWO_BETA
        + ","
        + LEAF_TWO
        + "],\"lower\":\"1.0.0\",\"upper\":\"2.0.0\"}";

    private readonly IJsonDownloader _jsonDownloader;

    public VersionFilteringTransformerTests(ITestOutputHelper output)
        : base(output)
    {
        this._jsonDownloader = GetSubstitute<IJsonDownloader>();
    }

    [Theory]
    [InlineData(FLAT_PATH)]
    [InlineData(INDEX_PATH)]
    [InlineData(PAGE_PATH)]
    public async Task GetFromUpstreamAsync_ReturnsUpstreamJsonUnchanged_WithDefaultSettingsAsync(string path)
    {
        const string UNTOUCHED = """{ "versions" : [ "1.0.0", "2.0.0-beta" ], "items" : [ ] }""";
        this.Upstream(path: path, json: UNTOUCHED);

        JsonResult? result = await this.GetAsync(filtering: new(), nuget: false, path: path);

        Assert.NotNull(result);
        Assert.Equal(expected: UNTOUCHED, actual: result.Value.Json);
        Assert.Equal(expected: UPSTREAM_ETAG, actual: result.Value.ETag);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetFromUpstreamAsync_FiltersFlatContainerIndex_ThenReplacesUrlsAsync(bool nuget)
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: nuget,
            path: FLAT_PATH
        );

        Assert.NotNull(result);
        Assert.Equal(
            expected: """{"versions":["1.0.0","2.0.0"],"source":"https://nuget.example.org/x"}""",
            actual: result.Value.Json
        );
        Assert.NotEqual(expected: UPSTREAM_ETAG, actual: result.Value.ETag);
        Assert.Equal(expected: 60, actual: result.Value.CacheMaxAgeSeconds);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_GivesDifferentETags_ForDifferentFilteredContentAsync()
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);

        JsonResult? stableOnly = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: false,
            path: FLAT_PATH
        );
        JsonResult? latestOnly = await this.GetAsync(
            filtering: new() { MaxVersions = 1 },
            nuget: false,
            path: FLAT_PATH
        );

        Assert.NotNull(stableOnly);
        Assert.NotNull(latestOnly);
        Assert.NotEqual(expected: stableOnly.Value.ETag, actual: latestOnly.Value.ETag);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_FiltersRegistrationIndex_InOneRequestAsync()
    {
        this.Upstream(path: INDEX_PATH, json: INLINE_INDEX_JSON);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: false,
            path: INDEX_PATH
        );

        Assert.NotNull(result);
        string expected = (
            "{\"count\":1,\"items\":[{\"@id\":\"https://api.nuget.org/v3/registration5-gz-semver2/example/index.json#page/1.0.0/2.0.0\",\"count\":2,\"items\":["
            + LEAF_ONE
            + ","
            + LEAF_TWO
            + "],\"lower\":\"1.0.0\",\"upper\":\"2.0.0\"}]}"
        ).Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal);
        Assert.Equal(expected: expected, actual: result.Value.Json);
        await this
            ._jsonDownloader.Received(1)
            .ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetFromUpstreamAsync_InlinesFilteredRemotePages_InRegistrationIndexAsync(bool nuget)
    {
        this.Upstream(path: INDEX_PATH, json: REMOTE_INDEX_JSON);
        this.Upstream(path: PAGE_PATH, json: PAGE_JSON);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: nuget,
            path: INDEX_PATH
        );

        Assert.NotNull(result);
        string expected = (
            "{\"count\":1,\"items\":[{\"@id\":\"https://api.nuget.org/v3/registration5-gz-semver2/example/page/1.0.0/2.0.0.json\",\"count\":2,\"lower\":\"1.0.0\",\"upper\":\"2.0.0\",\"items\":["
            + LEAF_ONE
            + ","
            + LEAF_TWO
            + "]}]}"
        ).Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal);
        Assert.Equal(expected: expected, actual: result.Value.Json);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_FiltersRegistrationPage_UsingThePackageIndexAsync()
    {
        this.Upstream(path: PAGE_PATH, json: PAGE_JSON);
        this.Upstream(path: INDEX_PATH, json: REMOTE_INDEX_JSON);

        JsonResult? result = await this.GetAsync(filtering: new() { MaxVersions = 1 }, nuget: false, path: PAGE_PATH);

        Assert.NotNull(result);
        string expected = (
            "{\"@id\":\"https://api.nuget.org/v3/registration5-gz-semver2/example/page/1.0.0/2.0.0.json\",\"count\":1,\"items\":["
            + LEAF_TWO
            + "],\"lower\":\"2.0.0\",\"upper\":\"2.0.0\"}"
        ).Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal);
        Assert.Equal(expected: expected, actual: result.Value.Json);
    }

    [Theory]
    [InlineData("/v3/registration5-gz-semver2/example/1.0.0.json", "")]
    [InlineData("/v3-flatcontainer/example/1.0.0/example.1.0.0.nupkg", "")]
    [InlineData(FLAT_PATH, "?semVerLevel=2.0.0")]
    public async Task GetFromUpstreamAsync_LeavesOtherRequestsUntouched_WhenFilteringAsync(
        string path,
        string queryString
    )
    {
        this.Upstream(path: path + queryString, json: FLAT_JSON);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: false,
            path: path,
            queryString: queryString
        );

        Assert.NotNull(result);
        Assert.Equal(
            expected: FLAT_JSON.Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal),
            actual: result.Value.Json
        );
        Assert.Equal(expected: UPSTREAM_ETAG, actual: result.Value.ETag);
    }

    [Theory]
    [InlineData(FLAT_PATH)]
    [InlineData(INDEX_PATH)]
    public async Task GetFromUpstreamAsync_ReturnsUnfilteredJson_WhenTheListingCannotBeFilteredAsync(string path)
    {
        const string MALFORMED = """{"versions":"https://api.nuget.org/x","items":"x"}""";
        this.Upstream(path: path, json: MALFORMED);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: false,
            path: path
        );

        Assert.NotNull(result);
        Assert.Equal(expected: """{"versions":"https://nuget.example.org/x","items":"x"}""", actual: result.Value.Json);
        Assert.Equal(expected: UPSTREAM_ETAG, actual: result.Value.ETag);
    }

    private void Upstream(string path, string json)
    {
        this._jsonDownloader.ReadUpstreamAsync(
                requestUri: new Uri(UPSTREAM + path),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(new JsonResponse(Json: json, ETag: UPSTREAM_ETAG));
    }

    private ValueTask<JsonResult?> GetAsync(FilteringConfig filtering, bool nuget, string path, string queryString = "")
    {
        IOptions<ProxyServerConfig> config = Options.Create(
            new ProxyServerConfig
            {
                // Sort order: priority, first upstream is used
                UpstreamUrls = [UPSTREAM],
                PublicUrl = PUBLIC,
                JsonMaxAgeSeconds = 60,
                Filtering = filtering,
            }
        );

        IJsonTransformer transformer = nuget
            ? new ApiNugetOrgJsonIndexTransformer(
                config,
                this._jsonDownloader,
                this.GetTypedLogger<ApiNugetOrgJsonIndexTransformer>()
            )
            : new StandardJsonIndexTransformer(
                config,
                this._jsonDownloader,
                this.GetTypedLogger<StandardJsonIndexTransformer>()
            );

        return transformer.GetFromUpstreamAsync(
            path: path,
            userAgent: null,
            queryString: queryString,
            cancellationToken: this.CancellationToken()
        );
    }
}
