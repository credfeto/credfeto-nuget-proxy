using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Logic.Services;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using FunFair.Test.Common;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Services;

public sealed class PackageStatusLookupTests : LoggingTestBase
{
    private const string UPSTREAM = "https://api.nuget.org";
    private const string INDEX_URL = UPSTREAM + "/v3/registration5-gz-semver2/example/index.json";
    private const string PAGE_URL = UPSTREAM + "/v3/registration5-gz-semver2/example/page/1.0.0/2.0.0.json";

    private readonly IJsonDownloader _jsonDownloader;

    public PackageStatusLookupTests(ITestOutputHelper output)
        : base(output)
    {
        this._jsonDownloader = GetSubstitute<IJsonDownloader>();
    }

    [Fact]
    public async Task LookupAsync_ReturnsNothing_WhenTheUpstreamIsNotNugetOrgAsync()
    {
        this.Upstream(url: INDEX_URL, json: InlineIndex(Leaf(version: "1.0.0")));

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: "https://packages.example.org",
            packageId: "Example",
            "1.0.0"
        );

        Assert.Empty(statuses);
        await this.DidNotDownloadAsync();
    }

    [Theory]
    [InlineData("../secret")]
    [InlineData("example/../other")]
    [InlineData("example?x=1")]
    public async Task LookupAsync_ReturnsNothing_WithoutDownloading_ForAnIdThatIsNotWellFormedAsync(string packageId)
    {
        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: packageId,
            "1.0.0"
        );

        Assert.Empty(statuses);
        await this.DidNotDownloadAsync();
    }

    [Fact]
    public async Task LookupAsync_ReturnsNothing_WithoutDownloading_WhenNoVersionsAreAskedForAsync()
    {
        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example"
        );

        Assert.Empty(statuses);
        await this.DidNotDownloadAsync();
    }

    [Fact]
    public async Task LookupAsync_ReportsAListedSafeVersionAsync()
    {
        this.Upstream(url: INDEX_URL, json: InlineIndex(Leaf(version: "1.0.0")));

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        PackageVersionStatus status = Assert.Single(statuses).Value;
        Assert.Equal(
            expected: new(
                listed: true,
                deprecated: false,
                vulnerable: false,
                severity: null,
                sameMajorSafeVersionAvailable: null
            ),
            actual: status
        );
    }

    [Fact]
    public async Task LookupAsync_ReportsUnlistedAndDeprecatedVersionsAsync()
    {
        this.Upstream(
            url: INDEX_URL,
            json: InlineIndex(
                Leaf(version: "1.0.0", extra: "\"listed\":false"),
                Leaf(version: "2.0.0", extra: "\"deprecation\":{\"reasons\":[\"Legacy\"]}")
            )
        );

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0",
            "2.0.0"
        );

        Assert.Equal(expected: false, actual: statuses["1.0.0"].Listed);
        Assert.Equal(expected: false, actual: statuses["1.0.0"].Deprecated);
        Assert.Equal(expected: true, actual: statuses["2.0.0"].Listed);
        Assert.Equal(expected: true, actual: statuses["2.0.0"].Deprecated);
    }

    [Fact]
    public async Task LookupAsync_ReportsTheHighestSeverity_AndASameMajorSafeVersionAsync()
    {
        this.Upstream(
            url: INDEX_URL,
            json: InlineIndex(
                Leaf(version: "1.0.0", extra: Vulnerabilities("\"1\"", "3")),
                Leaf(version: "1.1.0-beta"),
                Leaf(version: "1.2.0"),
                Leaf(version: "2.0.0")
            )
        );

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        Assert.Equal(
            expected: new(
                listed: true,
                deprecated: false,
                vulnerable: true,
                severity: VulnerabilitySeverity.Critical,
                sameMajorSafeVersionAvailable: true
            ),
            actual: statuses["1.0.0"]
        );
    }

    [Theory]
    [InlineData("1.1.0-beta")]
    [InlineData("2.0.0")]
    [InlineData("10.0.0")]
    public async Task LookupAsync_ReportsNoSameMajorSafeVersion_WhenOnlyAPreReleaseOrAnotherMajorIsSafeAsync(
        string safeVersion
    )
    {
        this.Upstream(
            url: INDEX_URL,
            json: InlineIndex(
                Leaf(version: "1.0.0", extra: Vulnerabilities("2")),
                Leaf(version: "1.1.0", extra: Vulnerabilities("0")),
                Leaf(version: "1.2.0", extra: "\"listed\":false"),
                Leaf(version: "1.3.0", extra: "\"deprecation\":{\"reasons\":[\"Legacy\"]}"),
                Leaf(version: safeVersion)
            )
        );

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        Assert.Equal(expected: VulnerabilitySeverity.High, actual: statuses["1.0.0"].Severity);
        Assert.Equal(expected: false, actual: statuses["1.0.0"].SameMajorSafeVersionAvailable);
    }

    [Fact]
    public async Task LookupAsync_MatchesVersions_IgnoringCaseAndBuildMetadataAsync()
    {
        this.Upstream(url: INDEX_URL, json: InlineIndex(Leaf(version: "1.0.0-Beta+abc", extra: "\"listed\":false")));

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0-beta"
        );

        Assert.Equal(expected: false, actual: statuses["1.0.0-beta"].Listed);
    }

    [Fact]
    public async Task LookupAsync_LeavesOutAVersionMissingFromTheRegistrationDataAsync()
    {
        this.Upstream(url: INDEX_URL, json: InlineIndex(Leaf(version: "1.0.0")));

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0",
            "9.9.9"
        );

        Assert.True(statuses.ContainsKey("1.0.0"), userMessage: "Expected the known version to have a status");
        Assert.False(statuses.ContainsKey("9.9.9"), userMessage: "Expected the missing version to have no status");
    }

    [Fact]
    public async Task LookupAsync_FollowsPagesThatAreOnlyLinkedAsync()
    {
        this.Upstream(
            url: INDEX_URL,
            json: $$"""{"count":1,"items":[{"@id":"{{PAGE_URL}}","count":1,"lower":"1.0.0","upper":"1.0.0"}]}"""
        );
        this.Upstream(
            url: PAGE_URL,
            json: $$"""{"@id":"{{PAGE_URL}}","items":[{{Leaf(version: "1.0.0", extra: "\"listed\":false")}}]}"""
        );

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        Assert.Equal(expected: false, actual: statuses["1.0.0"].Listed);
    }

    [Fact]
    public async Task LookupAsync_ReturnsNothing_ForAPageLinkedOutsideTheUpstreamAsync()
    {
        this.Upstream(
            url: INDEX_URL,
            json: """{"count":1,"items":[{"@id":"https://elsewhere.example.org/page.json","count":1}]}"""
        );

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        Assert.Empty(statuses);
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
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"items\":{}}")]
    public async Task LookupAsync_ReturnsNothing_WhenTheRegistrationIndexCannotBeReadAsync(string json)
    {
        this.Upstream(url: INDEX_URL, json: json);

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        Assert.Empty(statuses);
    }

    [Fact]
    public async Task LookupAsync_ReturnsNothing_WhenALinkedPageCannotBeReadAsync()
    {
        this.Upstream(
            url: INDEX_URL,
            json: $$"""{"count":2,"items":[{"items":[{{Leaf(version: "1.0.0")}}]},{"@id":"{{PAGE_URL}}","count":1}]}"""
        );
        this.Upstream(url: PAGE_URL, json: "not json");

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        Assert.Empty(statuses);
    }

    [Fact]
    public async Task LookupAsync_ReturnsNothing_WhenTheRegistrationDataIsMissingAsync()
    {
        this._jsonDownloader.ReadUpstreamAsync(
                requestUri: new Uri(INDEX_URL),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new HttpRequestException("Not found"));

        IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
            upstream: UPSTREAM,
            packageId: "Example",
            "1.0.0"
        );

        Assert.Empty(statuses);
    }

    private static string InlineIndex(params string[] leaves)
    {
        string items = string.Join(separator: ',', value: leaves);

        return $$"""{"count":1,"items":[{"@id":"{{INDEX_URL}}#page/all","count":{{leaves.Length}},"items":[{{items}}]}]}""";
    }

    private static string Leaf(string version, string extra = "\"listed\":true")
    {
        return $$$"""{"@id":"{{{UPSTREAM}}}/v3/registration5-gz-semver2/example/{{{version}}}.json","catalogEntry":{"id":"Example",{{{extra}}},"version":"{{{version}}}"}}""";
    }

    private static string Vulnerabilities(params string[] severities)
    {
        string items = string.Join(
            separator: ',',
            values: Array.ConvertAll(array: severities, converter: static severity => "{\"severity\":" + severity + "}")
        );

        return "\"vulnerabilities\":[" + items + "]";
    }

    private void Upstream(string url, string json)
    {
        this._jsonDownloader.ReadUpstreamAsync(
                requestUri: new Uri(url),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(new JsonResponse(Json: json, ETag: "\"etag\""));
    }

    private Task DidNotDownloadAsync()
    {
        return this
            ._jsonDownloader.DidNotReceive()
            .ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: Arg.Any<bool>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .AsTask();
    }

    private ValueTask<IReadOnlyDictionary<string, PackageVersionStatus>> LookupAsync(
        string upstream,
        string packageId,
        params string[] versions
    )
    {
        IPackageStatusLookup lookup = new PackageStatusLookup(
            config: Options.Create(new ProxyServerConfig { UpstreamUrls = [upstream] }),
            jsonDownloader: this._jsonDownloader,
            logger: this.GetTypedLogger<PackageStatusLookup>()
        );

        return lookup.LookupAsync(
            packageId: packageId,
            versions: versions,
            cancellationToken: this.CancellationToken()
        );
    }
}
