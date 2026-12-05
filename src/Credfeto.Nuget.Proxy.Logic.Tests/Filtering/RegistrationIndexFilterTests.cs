using System;
using System.Linq;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using Credfeto.Nuget.Proxy.Models.Config;
using FunFair.Test.Common;
using NSubstitute;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Filtering;

public sealed class RegistrationIndexFilterTests : LoggingTestBase
{
    private const string UPSTREAM = "https://api.nuget.org";
    private const string REGISTRATION = UPSTREAM + "/v3/registration5-gz-semver2/example";
    private const string INDEX_URI = REGISTRATION + "/index.json";
    private const string LOW_PAGE_URI = REGISTRATION + "/page/1.0.0/1.1.0.json";
    private const string HIGH_PAGE_URI = REGISTRATION + "/page/2.0.0-beta/2.1.0.json";

    private readonly IJsonDownloader _jsonDownloader;

    public RegistrationIndexFilterTests(ITestOutputHelper output)
        : base(output)
    {
        this._jsonDownloader = GetSubstitute<IJsonDownloader>();
    }

    [Fact]
    public async Task FilterIndexAsync_FiltersInlinedPages_AndRecomputesBoundsAsync()
    {
        string index = Index(
            InlinePage(id: "low", lower: "1.0.0-alpha", upper: "1.1.0", "1.0.0-alpha", "1.0.0", "1.1.0"),
            InlinePage(id: "high", lower: "2.0.0-beta", upper: "2.0.0-beta", "2.0.0-beta")
        );

        string? filtered = await this.CreateFilter(new() { IncludePreRelease = false })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(
            expected: Index(InlinePage(id: "low", lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0")),
            actual: filtered
        );
        await this.DidNotDownloadAnythingAsync();
    }

    [Fact]
    public async Task FilterIndexAsync_FetchesOnlyTheHighestPages_WhenMaxVersionsIsReachedAsync()
    {
        string index = Index(
            RemotePage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", count: 2),
            RemotePage(uri: HIGH_PAGE_URI, lower: "2.0.0-beta", upper: "2.1.0", count: 3)
        );
        this.Upstream(
            uri: HIGH_PAGE_URI,
            json: FetchedPage(uri: HIGH_PAGE_URI, lower: "2.0.0-beta", upper: "2.1.0", "2.0.0-beta", "2.0.0", "2.1.0")
        );

        string? filtered = await this.CreateFilter(new() { MaxVersions = 2 })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        string leaves = Leaves("2.0.0", "2.1.0");
        string expectedPage =
            $$"""{"@id":"{{HIGH_PAGE_URI}}","count":2,"lower":"2.0.0","upper":"2.1.0","items":[{{leaves}}]}""";
        Assert.Equal(expected: Index(expectedPage), actual: filtered);

        await this
            ._jsonDownloader.Received(1)
            .ReadUpstreamAsync(
                requestUri: new Uri(HIGH_PAGE_URI),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: true,
                cancellationToken: Arg.Any<CancellationToken>()
            );
        await this
            ._jsonDownloader.DidNotReceive()
            .ReadUpstreamAsync(
                requestUri: new Uri(LOW_PAGE_URI),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task FilterIndexAsync_InlinesEverySurvivingPageAsync()
    {
        string index = Index(
            RemotePage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", count: 2),
            InlinePage(id: "high", lower: "2.0.0-beta", upper: "2.1.0", "2.0.0-beta", "2.0.0", "2.1.0")
        );
        this.Upstream(
            uri: LOW_PAGE_URI,
            json: FetchedPage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0")
        );

        string? filtered = await this.CreateFilter(new() { IncludePreRelease = false })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        string lowLeaves = Leaves("1.0.0", "1.1.0");
        string expectedLowPage =
            $$"""{"@id":"{{LOW_PAGE_URI}}","count":2,"lower":"1.0.0","upper":"1.1.0","items":[{{lowLeaves}}]}""";
        Assert.Equal(
            expected: Index(expectedLowPage, InlinePage(id: "high", lower: "2.0.0", upper: "2.1.0", "2.0.0", "2.1.0")),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsLeavesWithoutAVersionAsync()
    {
        string index = Index(
            """{"@id":"odd","count":2,"items":[{"@id":"no-catalog-entry"},"not-an-object"],"lower":"1.0.0","upper":"2.0.0"}"""
        );

        string? filtered = await this.CreateFilter(new() { IncludePreRelease = false })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
    }

    [Theory]
    [InlineData("https://evil.example.com/page.json")]
    [InlineData("https://api.nuget.org.evil.example.com/page.json")]
    [InlineData("http://api.nuget.org/v3/page.json")]
    [InlineData("page.json")]
    public async Task FilterIndexAsync_ReturnsNull_WhenAPageIsNotOnTheUpstreamAsync(string pageUri)
    {
        string index = Index(RemotePage(uri: pageUri, lower: "1.0.0", upper: "1.1.0", count: 2));

        string? filtered = await this.CreateFilter(new() { IncludePreRelease = false })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Null(filtered);
        await this.DidNotDownloadAnythingAsync();
    }

    [Fact]
    public async Task FilterIndexAsync_ReturnsNull_WhenAFetchedPageHasNoItemsAsync()
    {
        string index = Index(RemotePage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", count: 2));
        this.Upstream(uri: LOW_PAGE_URI, json: """{"count":2}""");

        string? filtered = await this.CreateFilter(new() { IncludePreRelease = false })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Null(filtered);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"count":1}""")]
    [InlineData("""{"count":1,"items":{}}""")]
    [InlineData("""{"count":1,"items":[1]}""")]
    public async Task FilterIndexAsync_ReturnsNull_WhenTheIndexCannotBeReadAsync(string index)
    {
        string? filtered = await this.CreateFilter(new() { IncludePreRelease = false })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Null(filtered);
    }

    [Fact]
    public async Task FilterPageAsync_KeepsOnlyAllowedLeavesAsync()
    {
        this.UpstreamIndexWithTwoPages();

        string? filtered = await this.CreateFilter(new() { MaxVersions = 3 })
            .FilterPageAsync(
                pageJson: FetchedPage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0"),
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Equal(
            expected: FetchedPage(uri: LOW_PAGE_URI, lower: "1.1.0", upper: "1.1.0", "1.1.0"),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterPageAsync_EmptiesThePage_WhenNoLeafIsAllowedAsync()
    {
        this.UpstreamIndexWithTwoPages();

        string? filtered = await this.CreateFilter(new() { MaxVersions = 2 })
            .FilterPageAsync(
                pageJson: FetchedPage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0"),
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Equal(
            expected: $$"""{"@id":"{{LOW_PAGE_URI}}","count":0,"items":[],"lower":"1.0.0","upper":"1.1.0"}""",
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterPageAsync_ReturnsNull_WhenThePageCannotBeReadAsync()
    {
        string? filtered = await this.CreateFilter(new() { MaxVersions = 2 })
            .FilterPageAsync(
                pageJson: "not json",
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Null(filtered);
        await this.DidNotDownloadAnythingAsync();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"count":1,"items":[1]}""")]
    public async Task FilterPageAsync_ReturnsNull_WhenTheIndexCannotBeReadAsync(string index)
    {
        this.Upstream(uri: INDEX_URI, json: index);

        string? filtered = await this.CreateFilter(new() { MaxVersions = 2 })
            .FilterPageAsync(
                pageJson: FetchedPage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0"),
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Null(filtered);
    }

    private RegistrationIndexFilter CreateFilter(FilteringConfig config)
    {
        return new(filter: new(config), jsonDownloader: this._jsonDownloader, upstreamBaseUrl: UPSTREAM + "/");
    }

    private void UpstreamIndexWithTwoPages()
    {
        this.Upstream(
            uri: INDEX_URI,
            json: Index(
                InlinePage(id: "low", lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0"),
                InlinePage(id: "high", lower: "2.0.0", upper: "2.1.0", "2.0.0", "2.1.0")
            )
        );
    }

    private void Upstream(string uri, string json)
    {
        this._jsonDownloader.ReadUpstreamAsync(
                requestUri: new Uri(uri),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: true,
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(new JsonResponse(Json: json, ETag: "\"etag\""));
    }

    private async Task DidNotDownloadAnythingAsync()
    {
        await this
            ._jsonDownloader.DidNotReceive()
            .ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    private static string Index(params string[] pages)
    {
        string items = string.Join(separator: ',', value: pages);

        return $$"""{"@id":"{{INDEX_URI}}","count":{{pages.Length}},"items":[{{items}}]}""";
    }

    private static string InlinePage(string id, string lower, string upper, params string[] versions)
    {
        string leaves = Leaves(versions);

        return $$"""{"@id":"{{INDEX_URI}}#page/{{id}}","count":{{versions.Length}},"items":[{{leaves}}],"parent":"{{INDEX_URI}}","lower":"{{lower}}","upper":"{{upper}}"}""";
    }

    private static string RemotePage(string uri, string lower, string upper, int count)
    {
        return $$"""{"@id":"{{uri}}","count":{{count}},"lower":"{{lower}}","upper":"{{upper}}"}""";
    }

    private static string FetchedPage(string uri, string lower, string upper, params string[] versions)
    {
        string leaves = Leaves(versions);

        return $$"""{"@id":"{{uri}}","count":{{versions.Length}},"items":[{{leaves}}],"lower":"{{lower}}","upper":"{{upper}}"}""";
    }

    private static string Leaves(params string[] versions)
    {
        return string.Join(separator: ',', values: versions.Select(Leaf));
    }

    private static string Leaf(string version)
    {
        // The unknown property checks that leaf content the proxy does not understand is passed through
        return $$"""{"@id":"{{REGISTRATION}}/{{version}}.json","catalogEntry":{"id":"Example","version":"{{version}}","unknownProperty":[1,2]},"packageContent":"{{UPSTREAM}}/v3-flatcontainer/example/{{version}}/example.{{version}}.nupkg"}""";
    }
}
