using System;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Logic.Services;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using FunFair.Test.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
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
    private const string UNLISTED = "\"listed\":false";
    private const string DEPRECATED = "\"deprecation\":{\"reasons\":[\"Legacy\"]}";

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

    private static readonly DateTimeOffset Now = new(
        year: 2026,
        month: 6,
        day: 1,
        hour: 0,
        minute: 0,
        second: 0,
        offset: TimeSpan.Zero
    );

    private static readonly TimeSpan MinAge = TimeSpan.FromDays(7);

    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly IJsonDownloader _jsonDownloader;
    private readonly IStatsRecorder _statsRecorder;

    public VersionFilteringTransformerTests(ITestOutputHelper output)
        : base(output)
    {
        this._jsonDownloader = GetSubstitute<IJsonDownloader>();
        this._statsRecorder = GetSubstitute<IStatsRecorder>();
        this._statsRecorder.Enabled.Returns(true);
        this._currentTimeSource = GetSubstitute<ICurrentTimeSource>();
        this._currentTimeSource.UtcNow().Returns(Now);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_ReturnsStandardFlatContainerIndexUnchanged_WithDefaultSettingsAsync()
    {
        const string UNTOUCHED = """{ "versions" : [ "1.0.0", "2.0.0-beta" ] }""";
        this.Upstream(path: FLAT_PATH, json: UNTOUCHED);

        JsonResult? result = await this.GetAsync(filtering: new(), nuget: false, path: FLAT_PATH);

        Assert.NotNull(result);
        Assert.Equal(expected: UNTOUCHED, actual: result.Value.Json);
        Assert.Equal(expected: UPSTREAM_ETAG, actual: result.Value.ETag);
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
    [InlineData(UNLISTED)]
    [InlineData(DEPRECATED)]
    public async Task GetFromUpstreamAsync_DropsHiddenVersions_FromNugetOrgFlatContainerIndex_WithDefaultSettingsAsync(
        string status
    )
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(
                AgedLeaf(version: "1.0.0", age: MinAge),
                AgedLeaf(version: "2.0.0-beta", age: MinAge),
                StatusLeaf(version: "2.0.0", status: status)
            )
        );

        JsonResult? result = await this.GetAsync(filtering: new(), nuget: true, path: FLAT_PATH);

        Assert.NotNull(result);
        Assert.Equal(
            expected: """{"versions":["1.0.0","2.0.0-beta"],"source":"https://nuget.example.org/x"}""",
            actual: result.Value.Json
        );
        Assert.NotEqual(expected: UPSTREAM_ETAG, actual: result.Value.ETag, comparer: StringComparer.Ordinal);
        this._statsRecorder.Received(1).RecordFiltered(packageId: "example", versionsRemoved: 1);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_StillFiltersButRecordsNothing_WhenStatsAreDisabledAsync()
    {
        this._statsRecorder.Enabled.Returns(false);
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(AgedLeaf(version: "1.0.0", age: MinAge), StatusLeaf(version: "2.0.0", status: UNLISTED))
        );

        JsonResult? result = await this.GetAsync(filtering: new(), nuget: false, path: INDEX_PATH);

        Assert.NotNull(result);
        Assert.NotEqual(expected: UPSTREAM_ETAG, actual: result.Value.ETag, comparer: StringComparer.Ordinal);
        this._statsRecorder.DidNotReceive()
            .RecordFiltered(packageId: Arg.Any<string>(), versionsRemoved: Arg.Any<int>());
    }

    [Theory]
    [InlineData(false, UNLISTED)]
    [InlineData(false, DEPRECATED)]
    [InlineData(true, UNLISTED)]
    [InlineData(true, DEPRECATED)]
    public async Task GetFromUpstreamAsync_DropsHiddenVersions_FromRegistrationIndex_WithDefaultSettingsAsync(
        bool nuget,
        string status
    )
    {
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(AgedLeaf(version: "1.0.0", age: MinAge), StatusLeaf(version: "2.0.0", status: status))
        );

        JsonResult? result = await this.GetAsync(filtering: new(), nuget: nuget, path: INDEX_PATH);

        Assert.NotNull(result);
        Assert.Equal(
            expected: AgedIndex(AgedLeaf(version: "1.0.0", age: MinAge))
                .Replace(
                    oldValue: "\"upper\":\"2.0.0\"",
                    newValue: "\"upper\":\"1.0.0\"",
                    comparisonType: StringComparison.Ordinal
                )
                .Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal),
            actual: result.Value.Json
        );
        Assert.NotEqual(expected: UPSTREAM_ETAG, actual: result.Value.ETag, comparer: StringComparer.Ordinal);
        this._statsRecorder.Received(1).RecordFiltered(packageId: "example", versionsRemoved: 1);
    }

    [Theory]
    [InlineData(UNLISTED)]
    [InlineData(DEPRECATED)]
    public async Task GetFromUpstreamAsync_DropsHiddenVersions_FromRegistrationPage_WithDefaultSettingsAsync(
        string status
    )
    {
        this.Upstream(path: INDEX_PATH, json: REMOTE_INDEX_JSON);
        this.Upstream(
            path: PAGE_PATH,
            json: AgedPage(AgedLeaf(version: "1.0.0", age: MinAge), StatusLeaf(version: "2.0.0", status: status))
        );

        JsonResult? result = await this.GetAsync(filtering: new(), nuget: false, path: PAGE_PATH);

        Assert.NotNull(result);
        Assert.Equal(
            expected: AgedPage(AgedLeaf(version: "1.0.0", age: MinAge))
                .Replace(
                    oldValue: "\"upper\":\"2.0.0\"",
                    newValue: "\"upper\":\"1.0.0\"",
                    comparisonType: StringComparison.Ordinal
                )
                .Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal),
            actual: result.Value.Json
        );
        this._statsRecorder.Received(1).RecordFiltered(packageId: "example", versionsRemoved: 1);
    }

    [Theory]
    [InlineData(FLAT_PATH, FLAT_JSON)]
    [InlineData(PAGE_PATH, PAGE_JSON)]
    public async Task GetFromUpstreamAsync_ReturnsTheListingUnfiltered_WhenTheRegistrationIndexCannotBeDownloadedAsync(
        string path,
        string json
    )
    {
        this.Upstream(path: path, json: json);
        this._jsonDownloader.ReadUpstreamAsync(
                requestUri: new Uri(UPSTREAM + INDEX_PATH),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new HttpRequestException("Upstream unavailable"));

        JsonResult? result = await this.GetAsync(filtering: new(), nuget: true, path: path);

        Assert.NotNull(result);
        Assert.Equal(
            expected: json.Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal),
            actual: result.Value.Json
        );
        Assert.Equal(expected: UPSTREAM_ETAG, actual: result.Value.ETag);
        this._statsRecorder.DidNotReceive()
            .RecordFiltered(packageId: Arg.Any<string>(), versionsRemoved: Arg.Any<int>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetFromUpstreamAsync_FiltersFlatContainerIndex_ThenReplacesUrlsAsync(bool nuget)
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);
        this.Upstream(path: INDEX_PATH, json: INLINE_INDEX_JSON);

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
        Assert.NotEqual(expected: UPSTREAM_ETAG, actual: result.Value.ETag, comparer: StringComparer.Ordinal);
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
        Assert.NotEqual(
            expected: stableOnly.Value.ETag,
            actual: latestOnly.Value.ETag,
            comparer: StringComparer.Ordinal
        );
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

        // The upstream page is only linked, so its size comes from its count rather than its leaves
        this._statsRecorder.Received(1).RecordFiltered(packageId: "example", versionsRemoved: 1);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_RecordsNoFilterStats_WhenThePackageIdIsNotWellFormedAsync()
    {
        const string MALFORMED_ID_PATH = "/v3-flatcontainer/ex$ample/index.json";
        this.Upstream(path: MALFORMED_ID_PATH, json: FLAT_JSON);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: false,
            path: MALFORMED_ID_PATH
        );

        Assert.NotNull(result);
        Assert.Equal(
            expected: """{"versions":["1.0.0","2.0.0"],"source":"https://nuget.example.org/x"}""",
            actual: result.Value.Json
        );
        this._statsRecorder.DidNotReceive()
            .RecordFiltered(packageId: Arg.Any<string>(), versionsRemoved: Arg.Any<int>());
    }

    [Fact]
    public async Task GetFromUpstreamAsync_RecordsNoFilterStats_WhenTheOriginalSizeCannotBeReadAsync()
    {
        // The linked page carries no count, so how many versions the upstream listed is unknown
        const string UNCOUNTED_INDEX_JSON =
            """{"count":1,"items":[{"@id":"https://api.nuget.org/v3/registration5-gz-semver2/example/page/1.0.0/2.0.0.json","lower":"1.0.0","upper":"2.0.0"}]}""";
        this.Upstream(path: INDEX_PATH, json: UNCOUNTED_INDEX_JSON);
        this.Upstream(path: PAGE_PATH, json: PAGE_JSON);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: false,
            path: INDEX_PATH
        );

        Assert.NotNull(result);
        Assert.Contains(
            expectedSubstring: "/example/2.0.0.json",
            actualString: result.Value.Json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            expectedSubstring: "2.0.0-beta",
            actualString: result.Value.Json,
            comparisonType: StringComparison.Ordinal
        );
        this._statsRecorder.DidNotReceive()
            .RecordFiltered(packageId: Arg.Any<string>(), versionsRemoved: Arg.Any<int>());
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetFromUpstreamAsync_DoesNotReadTheClock_WhenMinAgeIsNotSetAsync(bool nuget)
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);
        this.Upstream(path: INDEX_PATH, json: INLINE_INDEX_JSON);

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false },
            nuget: nuget,
            path: FLAT_PATH
        );

        Assert.NotNull(result);

        // Only nuget.org's flat container listing reads the registration index, for the listing status of each version
        await this
            ._jsonDownloader.Received(nuget ? 2 : 1)
            .ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        this._currentTimeSource.DidNotReceive().UtcNow();
    }

    [Fact]
    public async Task GetFromUpstreamAsync_DropsTooYoungVersions_FromNugetOrgFlatContainerIndexAsync()
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(
                AgedLeaf(version: "1.0.0", age: MinAge),
                AgedLeaf(version: "2.0.0", age: MinAge - TimeSpan.FromTicks(1))
            )
        );

        JsonResult? result = await this.GetAsync(filtering: new() { MinAge = MinAge }, nuget: true, path: FLAT_PATH);

        Assert.NotNull(result);
        Assert.Equal(
            expected: """{"versions":["1.0.0","2.0.0-beta"],"source":"https://nuget.example.org/x"}""",
            actual: result.Value.Json
        );
    }

    [Fact]
    public async Task GetFromUpstreamAsync_CombinesMinAge_WithTheOtherSettingsAsync()
    {
        this.Upstream(path: FLAT_PATH, json: """{"versions":["1.0.0","1.1.0","2.0.0-beta","2.0.0"]}""");
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(
                AgedLeaf(version: "1.0.0", age: MinAge * 3),
                AgedLeaf(version: "1.1.0", age: MinAge * 2),
                AgedLeaf(version: "2.0.0-beta", age: MinAge * 2),
                AgedLeaf(version: "2.0.0", age: TimeSpan.FromHours(1))
            )
        );

        JsonResult? result = await this.GetAsync(
            filtering: new()
            {
                IncludePreRelease = false,
                MaxVersions = 1,
                MinAge = MinAge,
            },
            nuget: true,
            path: FLAT_PATH
        );

        Assert.NotNull(result);
        Assert.Equal(expected: """{"versions":["1.1.0"]}""", actual: result.Value.Json);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_LeavesStandardFlatContainerIndexUnaged_WhenMinAgeIsSetAsync()
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);

        JsonResult? result = await this.GetAsync(filtering: new() { MinAge = MinAge }, nuget: false, path: FLAT_PATH);

        Assert.NotNull(result);
        Assert.Equal(
            expected: """{"versions":["1.0.0","2.0.0-beta","2.0.0"],"source":"https://nuget.example.org/x"}""",
            actual: result.Value.Json
        );
        await this
            ._jsonDownloader.Received(1)
            .ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetFromUpstreamAsync_ReturnsAnEmptyFlatContainerIndex_WhenEveryVersionIsTooYoungAsync()
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(
                AgedLeaf(version: "1.0.0", age: TimeSpan.FromDays(1)),
                AgedLeaf(version: "2.0.0-beta", age: TimeSpan.FromDays(1)),
                AgedLeaf(version: "2.0.0", age: TimeSpan.Zero)
            )
        );

        JsonResult? result = await this.GetAsync(filtering: new() { MinAge = MinAge }, nuget: true, path: FLAT_PATH);

        Assert.NotNull(result);
        Assert.Equal(expected: """{"versions":[],"source":"https://nuget.example.org/x"}""", actual: result.Value.Json);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetFromUpstreamAsync_ReturnsAnEmptyRegistrationIndex_WhenEveryVersionIsTooYoungAsync(bool nuget)
    {
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(
                AgedLeaf(version: "1.0.0", age: TimeSpan.FromDays(1)),
                AgedLeaf(version: "2.0.0", age: TimeSpan.Zero)
            )
        );

        JsonResult? result = await this.GetAsync(filtering: new() { MinAge = MinAge }, nuget: nuget, path: INDEX_PATH);

        Assert.NotNull(result);
        Assert.Equal(expected: """{"count":0,"items":[]}""", actual: result.Value.Json);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_ReturnsUnfilteredFlatContainerIndex_WhenTheAgesCannotBeReadAsync()
    {
        this.Upstream(path: FLAT_PATH, json: FLAT_JSON);
        this.Upstream(path: INDEX_PATH, json: "not json");

        JsonResult? result = await this.GetAsync(
            filtering: new() { IncludePreRelease = false, MinAge = MinAge },
            nuget: true,
            path: FLAT_PATH
        );

        Assert.NotNull(result);
        Assert.Equal(
            expected: FLAT_JSON.Replace(oldValue: UPSTREAM, newValue: PUBLIC, comparisonType: StringComparison.Ordinal),
            actual: result.Value.Json
        );
        Assert.Equal(expected: UPSTREAM_ETAG, actual: result.Value.ETag);
    }

    [Theory]
    [InlineData(FLAT_PATH, "example")]
    [InlineData(FLAT_PATH, "EXAMPLE")]
    [InlineData(FLAT_PATH, "exam*")]
    [InlineData(INDEX_PATH, "example")]
    [InlineData(INDEX_PATH, "EXAMPLE")]
    [InlineData(INDEX_PATH, "exam*")]
    [InlineData(PAGE_PATH, "example")]
    [InlineData(PAGE_PATH, "EXAMPLE")]
    [InlineData(PAGE_PATH, "exam*")]
    public async Task GetFromUpstreamAsync_KeepsTooYoungVersions_WhenThePackageIsMinAgeExemptAsync(
        string path,
        string pattern
    )
    {
        string upstreamJson = this.UpstreamWithYoungVersion(path);

        JsonResult? result = await this.GetAsync(
            filtering: new() { MinAge = MinAge, MinAgeExempt = [pattern] },
            nuget: true,
            path: path
        );

        string publicJson = upstreamJson.Replace(
            oldValue: UPSTREAM,
            newValue: PUBLIC,
            comparisonType: StringComparison.Ordinal
        );

        Assert.NotNull(result);
        Assert.Equal(expected: publicJson, actual: result.Value.Json);
    }

    [Theory]
    [InlineData(FLAT_PATH, "exampl")]
    [InlineData(FLAT_PATH, "examples")]
    [InlineData(FLAT_PATH, "example.*")]
    [InlineData(INDEX_PATH, "exampl")]
    [InlineData(INDEX_PATH, "examples")]
    [InlineData(INDEX_PATH, "example.*")]
    [InlineData(PAGE_PATH, "exampl")]
    [InlineData(PAGE_PATH, "examples")]
    [InlineData(PAGE_PATH, "example.*")]
    public async Task GetFromUpstreamAsync_HoldsBackTooYoungVersions_WhenNoExemptionMatchesAsync(
        string path,
        string pattern
    )
    {
        string upstreamJson = this.UpstreamWithYoungVersion(path);

        JsonResult? result = await this.GetAsync(
            filtering: new() { MinAge = MinAge, MinAgeExempt = [pattern] },
            nuget: true,
            path: path
        );

        string publicJson = upstreamJson.Replace(
            oldValue: UPSTREAM,
            newValue: PUBLIC,
            comparisonType: StringComparison.Ordinal
        );

        Assert.NotNull(result);
        Assert.NotEqual(expected: publicJson, actual: result.Value.Json, comparer: StringComparer.Ordinal);
        Assert.NotEqual(expected: UPSTREAM_ETAG, actual: result.Value.ETag, comparer: StringComparer.Ordinal);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_StillAppliesTheOtherSettings_WhenThePackageIsMinAgeExemptAsync()
    {
        this.Upstream(path: FLAT_PATH, json: """{"versions":["1.0.0","1.1.0","2.0.0-beta","2.0.0"]}""");
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(
                AgedLeaf(version: "1.0.0", age: MinAge * 3),
                AgedLeaf(version: "1.1.0", age: MinAge * 2),
                AgedLeaf(version: "2.0.0-beta", age: MinAge * 2),
                AgedLeaf(version: "2.0.0", age: TimeSpan.FromHours(1))
            )
        );

        JsonResult? result = await this.GetAsync(
            filtering: new()
            {
                IncludePreRelease = false,
                MaxVersions = 1,
                MinAge = MinAge,
                MinAgeExempt = ["Example"],
            },
            nuget: true,
            path: FLAT_PATH
        );

        Assert.NotNull(result);
        Assert.Equal(expected: """{"versions":["2.0.0"]}""", actual: result.Value.Json);
        await this
            ._jsonDownloader.Received(2)
            .ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        this._currentTimeSource.DidNotReceive().UtcNow();
    }

    [Fact]
    public async Task GetFromUpstreamAsync_StillDropsPreReleases_FromAMinAgeExemptRegistrationIndexAsync()
    {
        this.Upstream(
            path: INDEX_PATH,
            json: AgedIndex(
                AgedLeaf(version: "1.0.0", age: MinAge * 2),
                AgedLeaf(version: "2.0.0-beta", age: MinAge * 2),
                AgedLeaf(version: "2.0.0", age: TimeSpan.FromHours(1))
            )
        );

        JsonResult? result = await this.GetAsync(
            filtering: new()
            {
                IncludePreRelease = false,
                MinAge = MinAge,
                MinAgeExempt = ["Example"],
            },
            nuget: true,
            path: INDEX_PATH
        );

        Assert.NotNull(result);
        Assert.Contains(
            expectedSubstring: "\"version\":\"1.0.0\"",
            actualString: result.Value.Json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.Contains(
            expectedSubstring: "\"version\":\"2.0.0\"",
            actualString: result.Value.Json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            expectedSubstring: "2.0.0-beta",
            actualString: result.Value.Json,
            comparisonType: StringComparison.Ordinal
        );
    }

    private string UpstreamWithYoungVersion(string path)
    {
        // Sort order: version, ascending, with the newest version published too recently
        string[] leaves =
        [
            AgedLeaf(version: "1.0.0", age: MinAge * 2),
            AgedLeaf(version: "2.0.0", age: TimeSpan.FromHours(1)),
        ];
        string index = AgedIndex(leaves);
        this.Upstream(path: INDEX_PATH, json: index);

        if (StringComparer.Ordinal.Equals(x: path, y: INDEX_PATH))
        {
            return index;
        }

        string listing = StringComparer.Ordinal.Equals(x: path, y: FLAT_PATH)
            ? """{"versions":["1.0.0","2.0.0"]}"""
            : AgedPage(leaves);
        this.Upstream(path: path, json: listing);

        return listing;
    }

    private static string AgedPage(params string[] leaves)
    {
        string items = string.Join(separator: ',', value: leaves);

        return $$"""{"@id":"{{UPSTREAM}}{{PAGE_PATH}}","count":{{leaves.Length}},"items":[{{items}}],"lower":"1.0.0","upper":"2.0.0"}""";
    }

    private static string AgedIndex(params string[] leaves)
    {
        string items = string.Join(separator: ',', value: leaves);

        return $$"""{"count":1,"items":[{"@id":"{{UPSTREAM}}{{INDEX_PATH}}#page/all","count":{{leaves.Length}},"items":[{{items}}],"lower":"1.0.0","upper":"2.0.0"}]}""";
    }

    private static string AgedLeaf(string version, in TimeSpan age)
    {
        string published = (Now - age).ToString(
            format: "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
            formatProvider: CultureInfo.InvariantCulture
        );

        return $$$"""{"@id":"{{{UPSTREAM}}}{{{REGISTRATION_PATH}}}/{{{version}}}.json","catalogEntry":{"id":"Example","published":"{{{published}}}","version":"{{{version}}}"}}""";
    }

    private static string StatusLeaf(string version, string status)
    {
        return $$$"""{"@id":"{{{UPSTREAM}}}{{{REGISTRATION_PATH}}}/{{{version}}}.json","catalogEntry":{"id":"Example",{{{status}}},"version":"{{{version}}}"}}""";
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
                PublicUrl = new(PUBLIC),
                JsonMaxAgeSeconds = 60,
                Filtering = filtering,
            }
        );

        IJsonTransformer transformer = nuget
            ? new ApiNugetOrgJsonIndexTransformer(
                config,
                this._jsonDownloader,
                this._currentTimeSource,
                this._statsRecorder,
                NullLoggerFactory.Instance,
                this.GetTypedLogger<ApiNugetOrgJsonIndexTransformer>()
            )
            : new StandardJsonIndexTransformer(
                config,
                this._jsonDownloader,
                this._currentTimeSource,
                this._statsRecorder,
                NullLoggerFactory.Instance,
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
