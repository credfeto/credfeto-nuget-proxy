using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using Credfeto.Nuget.Proxy.Models.Config;
using FunFair.Test.Common;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Filtering;

public sealed class RegistrationIndexFilterTests : LoggingTestBase
{
    private const string UPSTREAM = "https://api.nuget.org";
    private const string REGISTRATION = UPSTREAM + "/v3/registration5-gz-semver2/example";
    private const string INDEX_URI = REGISTRATION + "/index.json";
    private const string LOW_PAGE_URI = REGISTRATION + "/page/1.0.0/1.1.0.json";
    private const string HIGH_PAGE_URI = REGISTRATION + "/page/2.0.0-beta/2.1.0.json";
    private const string UNLISTED = "\"listed\":false";
    private const string DEPRECATED = "\"deprecation\":{\"reasons\":[\"Legacy\"]}";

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

    private static readonly TimeSpan JustTooYoung = MinAge - TimeSpan.FromTicks(1);

    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly List<string> _heldBackVersions;
    private readonly IJsonDownloader _jsonDownloader;
    private readonly List<string> _loggedEvents;
    private readonly ILogger<RegistrationIndexFilter> _logger;

    public RegistrationIndexFilterTests(ITestOutputHelper output)
        : base(output)
    {
        this._jsonDownloader = GetSubstitute<IJsonDownloader>();
        this._currentTimeSource = GetSubstitute<ICurrentTimeSource>();
        this._currentTimeSource.UtcNow().Returns(Now);
        this._logger = GetSubstitute<ILogger<RegistrationIndexFilter>>();

        // Sort order: call order
        this._heldBackVersions = [];

        // Sort order: call order
        this._loggedEvents = [];
        this.CaptureHeldBackVersions();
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

    [Fact]
    public async Task FilterIndexAsync_KeepsVersionsExactlyMinAgeOld_AndDropsYoungerOnesAsync()
    {
        string old = AgedLeaf(version: "1.0.0", age: MinAge * 2);
        string boundary = AgedLeaf(version: "1.1.0", age: MinAge);
        string young = AgedLeaf(version: "1.2.0", age: JustTooYoung);
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.2.0", old, boundary, young));

        string? filtered = await this.CreateFilter(new() { MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(
            expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", old, boundary)),
            actual: filtered
        );
        await this.DidNotDownloadAnythingAsync();
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsVersionsWithoutAReadablePublishDateAsync()
    {
        string noDate = Leaf("1.0.0");
        string badDate = LeafPublishedAt(version: "1.1.0", published: "not a date");
        string young = AgedLeaf(version: "1.2.0", age: TimeSpan.Zero);
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.2.0", noDate, badDate, young));

        string? filtered = await this.CreateFilter(new() { MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(
            expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", noDate, badDate)),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterIndexAsync_CombinesMinAge_WithIncludePreReleaseAsync()
    {
        string stable = AgedLeaf(version: "1.0.0", age: MinAge * 2);
        string oldBeta = AgedLeaf(version: "1.1.0-beta", age: MinAge * 2);
        string youngStable = AgedLeaf(version: "1.1.0", age: JustTooYoung);
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", stable, oldBeta, youngStable));

        string? filtered = await this.CreateFilter(new() { IncludePreRelease = false, MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(
            expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", stable)),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsWalkingDown_WhenTheHighestPageIsTooYoungForMaxVersionsAsync()
    {
        string index = Index(
            RemotePage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", count: 2),
            RemotePage(uri: HIGH_PAGE_URI, lower: "2.0.0", upper: "2.1.0", count: 2)
        );
        string lowOne = AgedLeaf(version: "1.0.0", age: MinAge * 3);
        string lowTwo = AgedLeaf(version: "1.1.0", age: MinAge * 2);
        this.Upstream(
            uri: LOW_PAGE_URI,
            json: FetchedPageOf(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", lowOne, lowTwo)
        );
        this.Upstream(
            uri: HIGH_PAGE_URI,
            json: FetchedPageOf(
                uri: HIGH_PAGE_URI,
                lower: "2.0.0",
                upper: "2.1.0",
                AgedLeaf(version: "2.0.0", age: JustTooYoung),
                AgedLeaf(version: "2.1.0", age: TimeSpan.Zero)
            )
        );

        string? filtered = await this.CreateFilter(new() { MaxVersions = 1, MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        string expectedPage =
            $$"""{"@id":"{{LOW_PAGE_URI}}","count":1,"lower":"1.1.0","upper":"1.1.0","items":[{{lowTwo}}]}""";
        Assert.Equal(expected: Index(expectedPage), actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_ReturnsAnEmptyIndex_WhenEveryVersionIsTooYoungAsync()
    {
        string index = Index(
            InlinePageOf(
                id: "low",
                lower: "1.0.0",
                upper: "1.1.0",
                AgedLeaf(version: "1.0.0", age: JustTooYoung),
                AgedLeaf(version: "1.1.0", age: TimeSpan.Zero)
            )
        );

        string? filtered = await this.CreateFilter(new() { MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: Index(), actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_LogsEachVersionHeldBackByAgeAsync()
    {
        this._logger.IsEnabled(LogLevel.Information).Returns(true);
        string index = Index(
            InlinePageOf(
                id: "low",
                lower: "1.0.0",
                upper: "1.1.0",
                AgedLeaf(version: "1.0.0", age: MinAge),
                AgedLeaf(version: "1.1.0", age: JustTooYoung)
            )
        );

        await this.CreateFilter(new() { MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        // Sort order: call order
        string[] expected = ["1.1.0"];
        Assert.Equal(expected: expected, actual: this.HeldBackVersionsLogged());
    }

    [Fact]
    public async Task FilterIndexAsync_DoesNotReadTheClock_WhenMinAgeIsNotSetAsync()
    {
        this._logger.IsEnabled(LogLevel.Information).Returns(true);
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", AgedLeaf(version: "1.0.0", age: TimeSpan.Zero))
        );

        string? filtered = await this.CreateFilter(new() { MaxVersions = 5 })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
        this._currentTimeSource.DidNotReceive().UtcNow();
        Assert.Empty(this.HeldBackVersionsLogged());
    }

    [Fact]
    public async Task FilterPageAsync_DropsTooYoungLeavesAsync()
    {
        string old = AgedLeaf(version: "1.0.0", age: MinAge);
        string young = AgedLeaf(version: "1.1.0", age: JustTooYoung);
        this.Upstream(uri: INDEX_URI, json: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", old, young)));

        string? filtered = await this.CreateFilter(new() { MinAge = MinAge })
            .FilterPageAsync(
                pageJson: FetchedPageOf(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", old, young),
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Equal(expected: FetchedPageOf(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.0.0", old), actual: filtered);
    }

    [Theory]
    [InlineData(UNLISTED)]
    [InlineData(DEPRECATED)]
    public async Task FilterIndexAsync_DropsHiddenVersions_WithDefaultSettingsAsync(string status)
    {
        string kept = Leaf("1.0.0");
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", kept, LeafWithStatus(version: "1.1.0", status))
        );

        string? filtered = await this.CreateFilter(new())
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", kept)), actual: filtered);
    }

    [Theory]
    [InlineData("\"listed\":true")]
    [InlineData("\"listed\":\"false\"")]
    [InlineData("\"deprecation\":null")]
    public async Task FilterIndexAsync_KeepsVersionsThatAreListedAndNotDeprecatedAsync(string status)
    {
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", LeafWithStatus(version: "1.0.0", status))
        );

        string? filtered = await this.CreateFilter(new())
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
    }

    [Theory]
    [InlineData(UNLISTED)]
    [InlineData(DEPRECATED)]
    public async Task FilterIndexAsync_KeepsWalkingDown_WhenTheHighestPageIsHiddenForMaxVersionsAsync(string status)
    {
        string index = Index(
            RemotePage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", count: 2),
            RemotePage(uri: HIGH_PAGE_URI, lower: "2.0.0", upper: "2.1.0", count: 2)
        );
        this.Upstream(
            uri: LOW_PAGE_URI,
            json: FetchedPage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0")
        );
        this.Upstream(
            uri: HIGH_PAGE_URI,
            json: FetchedPageOf(
                uri: HIGH_PAGE_URI,
                lower: "2.0.0",
                upper: "2.1.0",
                LeafWithStatus(version: "2.0.0", status),
                LeafWithStatus(version: "2.1.0", status)
            )
        );

        string? filtered = await this.CreateFilter(new() { MaxVersions = 1 })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        string expectedPage =
            $$"""{"@id":"{{LOW_PAGE_URI}}","count":1,"lower":"1.1.0","upper":"1.1.0","items":[{{Leaf("1.1.0")}}]}""";
        Assert.Equal(expected: Index(expectedPage), actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_DropsHiddenVersions_AndStillAppliesMinAgeAsync()
    {
        string old = AgedLeaf(version: "1.0.0", age: MinAge * 2);
        string oldUnlisted = LeafWithStatus(version: "1.1.0", UNLISTED);
        string young = AgedLeaf(version: "1.2.0", age: JustTooYoung);
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.2.0", old, oldUnlisted, young));

        string? filtered = await this.CreateFilter(new() { MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", old)), actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_ReturnsNull_AndLogsAWarning_WhenAPageCannotBeDownloadedAsync()
    {
        this._logger.IsEnabled(LogLevel.Warning).Returns(true);
        string index = Index(RemotePage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", count: 2));
        this.UpstreamFails(LOW_PAGE_URI);

        string? filtered = await this.CreateFilter(new())
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Null(filtered);
        Assert.Contains(
            expected: "RegistrationDataUnavailable",
            collection: this._loggedEvents,
            comparer: StringComparer.Ordinal
        );
    }

    [Theory]
    [InlineData(UNLISTED)]
    [InlineData(DEPRECATED)]
    public async Task FilterPageAsync_DropsHiddenLeaves_WithDefaultSettingsAsync(string status)
    {
        string kept = Leaf("1.0.0");
        string hidden = LeafWithStatus(version: "1.1.0", status);
        this.Upstream(
            uri: INDEX_URI,
            json: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", kept, hidden))
        );

        string? filtered = await this.CreateFilter(new())
            .FilterPageAsync(
                pageJson: FetchedPageOf(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", kept, hidden),
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Equal(
            expected: FetchedPageOf(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.0.0", kept),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterPageAsync_ReturnsNull_AndLogsAWarning_WhenTheIndexCannotBeDownloadedAsync()
    {
        this._logger.IsEnabled(LogLevel.Warning).Returns(true);
        this.UpstreamFails(INDEX_URI);

        string? filtered = await this.CreateFilter(new())
            .FilterPageAsync(
                pageJson: FetchedPage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", "1.0.0", "1.1.0"),
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Null(filtered);
        Assert.Contains(
            expected: "RegistrationDataUnavailable",
            collection: this._loggedEvents,
            comparer: StringComparer.Ordinal
        );
    }

    [Fact]
    public async Task GetHiddenVersionsAsync_ReturnsUnlistedDeprecatedAndTooYoungVersionsAsync()
    {
        this.Upstream(
            uri: INDEX_URI,
            json: Index(
                InlinePageOf(
                    id: "low",
                    lower: "1.0.0",
                    upper: "1.3.0",
                    AgedLeaf(version: "1.0.0", age: MinAge),
                    LeafWithStatus(version: "1.1.0", UNLISTED),
                    LeafWithStatus(version: "1.2.0", DEPRECATED),
                    AgedLeaf(version: "1.3.0", age: JustTooYoung)
                )
            )
        );

        IReadOnlySet<string>? hidden = await this.CreateFilter(new() { MinAge = MinAge })
            .GetHiddenVersionsAsync(
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.NotNull(hidden);

        // Sort order: ordinal, ascending
        string[] expected = ["1.1.0", "1.2.0", "1.3.0"];
        string[] actual = [.. hidden.Order(StringComparer.Ordinal)];
        Assert.Equal(expected: expected, actual: actual);
    }

    [Fact]
    public async Task GetHiddenVersionsAsync_ReturnsUnlistedAndDeprecatedVersions_WhenMinAgeIsNotSetAsync()
    {
        this.Upstream(
            uri: INDEX_URI,
            json: Index(
                InlinePageOf(
                    id: "low",
                    lower: "1.0.0",
                    upper: "1.2.0",
                    AgedLeaf(version: "1.0.0", age: TimeSpan.Zero),
                    LeafWithStatus(version: "1.1.0", UNLISTED),
                    LeafWithStatus(version: "1.2.0", DEPRECATED)
                )
            )
        );

        IReadOnlySet<string>? hidden = await this.CreateFilter(new())
            .GetHiddenVersionsAsync(
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.NotNull(hidden);

        // Sort order: ordinal, ascending
        string[] expected = ["1.1.0", "1.2.0"];
        string[] actual = [.. hidden.Order(StringComparer.Ordinal)];
        Assert.Equal(expected: expected, actual: actual);
    }

    [Fact]
    public async Task GetHiddenVersionsAsync_ReturnsNull_AndLogsAWarning_WhenTheIndexCannotBeDownloadedAsync()
    {
        this._logger.IsEnabled(LogLevel.Warning).Returns(true);
        this.UpstreamFails(INDEX_URI);

        IReadOnlySet<string>? hidden = await this.CreateFilter(new())
            .GetHiddenVersionsAsync(
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Null(hidden);
        Assert.Contains(
            expected: "RegistrationDataUnavailable",
            collection: this._loggedEvents,
            comparer: StringComparer.Ordinal
        );
    }

    [Fact]
    public async Task GetHiddenVersionsAsync_ReturnsTooYoungVersions_WithoutBuildMetadataAsync()
    {
        this.Upstream(
            uri: INDEX_URI,
            json: Index(
                InlinePageOf(
                    id: "low",
                    lower: "1.0.0",
                    upper: "1.2.0-BETA",
                    AgedLeaf(version: "1.0.0", age: MinAge),
                    AgedLeaf(version: "1.1.0+build.5", age: JustTooYoung),
                    AgedLeaf(version: "1.2.0-BETA", age: TimeSpan.Zero)
                )
            )
        );

        IReadOnlySet<string>? hidden = await this.CreateFilter(new() { MinAge = MinAge })
            .GetHiddenVersionsAsync(
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.NotNull(hidden);

        // Sort order: ordinal, ascending
        string[] expected = ["1.1.0", "1.2.0-BETA"];
        string[] actual = [.. hidden.Order(StringComparer.Ordinal)];
        Assert.Equal(expected: expected, actual: actual);
        Assert.True(
            hidden.Contains("1.2.0-beta"),
            userMessage: "Expected the hidden set to match versions case-insensitively"
        );
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"count":1,"items":[1]}""")]
    public async Task GetHiddenVersionsAsync_ReturnsNull_WhenTheIndexCannotBeReadAsync(string index)
    {
        this.Upstream(uri: INDEX_URI, json: index);

        IReadOnlySet<string>? hidden = await this.CreateFilter(new() { MinAge = MinAge })
            .GetHiddenVersionsAsync(
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Null(hidden);
    }

    [Fact]
    public async Task FilterIndexAsync_HidesVulnerableVersions_WhenANewerSafeVersionExistsAsync()
    {
        string safe = Leaf("1.1.0");
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", VulnerableLeaf("1.0.0"), safe));

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: Index(InlinePageOf(id: "low", lower: "1.1.0", upper: "1.1.0", safe)), actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsTheNewestVulnerableVersion_WhenOnlyOlderSafeVersionsExistAsync()
    {
        string index = Index(
            InlinePageOf(
                id: "low",
                lower: "1.0.0",
                upper: "1.2.0",
                VulnerableLeaf("1.0.0"),
                Leaf("1.1.0"),
                VulnerableLeaf("1.2.0")
            )
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(
            expected: Index(
                InlinePageOf(id: "low", lower: "1.1.0", upper: "1.2.0", Leaf("1.1.0"), VulnerableLeaf("1.2.0"))
            ),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsEveryVersion_WhenEveryVersionIsVulnerableAsync()
    {
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", VulnerableLeaf("1.0.0"), VulnerableLeaf("1.1.0"))
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsVulnerableVersions_WhenHideVulnerableIsOffAsync()
    {
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", VulnerableLeaf("1.0.0"), Leaf("1.1.0"))
        );

        string? filtered = await this.CreateFilter(new())
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
    }

    [Theory]
    [InlineData("""{"severity":"0"}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":"1"}""", VulnerabilitySeverity.Moderate)]
    [InlineData("""{"severity":"3"}""", VulnerabilitySeverity.High)]
    [InlineData("""{"severity":"3"}""", VulnerabilitySeverity.Critical)]
    [InlineData("""{"severity":2}""", VulnerabilitySeverity.High)]
    [InlineData("""{"severity":"0"},{"severity":"3"}""", VulnerabilitySeverity.Critical)]
    [InlineData("""{"severity":"x"},{"severity":"2"}""", VulnerabilitySeverity.Low)]
    public async Task FilterIndexAsync_HidesVulnerableVersions_WhenAnAdvisoryMeetsTheMinimumSeverityAsync(
        string advisories,
        VulnerabilitySeverity minimum
    )
    {
        string safe = Leaf("1.1.0");
        string vulnerable = LeafWithStatus(version: "1.0.0", Vulnerabilities(advisories));
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", vulnerable, safe));

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true, MinVulnerabilitySeverity = minimum })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: Index(InlinePageOf(id: "low", lower: "1.1.0", upper: "1.1.0", safe)), actual: filtered);
    }

    [Theory]
    [InlineData("""{"severity":"0"}""", VulnerabilitySeverity.Moderate)]
    [InlineData("""{"severity":"1"}""", VulnerabilitySeverity.High)]
    [InlineData("""{"severity":"2"}""", VulnerabilitySeverity.Critical)]
    [InlineData("""{"severity":1}""", VulnerabilitySeverity.High)]
    [InlineData("""{"severity":"0"},{"severity":"1"}""", VulnerabilitySeverity.High)]
    [InlineData("""{"severity":"4"}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":4}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":"-1"}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":-1}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":" 1"}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":"High"}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":1.5}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":true}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":null}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"severity":{}}""", VulnerabilitySeverity.Low)]
    [InlineData("""{"advisoryUrl":"https://example.com/advisory"}""", VulnerabilitySeverity.Low)]
    [InlineData("\"2\"", VulnerabilitySeverity.Low)]
    [InlineData("", VulnerabilitySeverity.Low)]
    public async Task FilterIndexAsync_KeepsVersions_WhenNoAdvisoryMeetsTheMinimumSeverityAsync(
        string advisories,
        VulnerabilitySeverity minimum
    )
    {
        string vulnerable = LeafWithStatus(version: "1.0.0", Vulnerabilities(advisories));
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", vulnerable, Leaf("1.1.0")));

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true, MinVulnerabilitySeverity = minimum })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
    }

    [Theory]
    [InlineData("\"vulnerabilities\":{\"severity\":\"2\"}")]
    [InlineData("\"vulnerabilities\":null")]
    public async Task FilterIndexAsync_KeepsVersions_WhenTheVulnerabilitiesAreNotAListAsync(string status)
    {
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", LeafWithStatus("1.0.0", status), Leaf("1.1.0"))
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
    }

    [Theory]
    [InlineData(UNLISTED)]
    [InlineData(DEPRECATED)]
    public async Task FilterIndexAsync_KeepsVulnerableVersions_WhenTheNewerSafeVersionIsHiddenAsync(string status)
    {
        string vulnerable = VulnerableLeaf("1.0.0");
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", vulnerable, LeafWithStatus("1.1.0", status))
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(
            expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", vulnerable)),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsVulnerableVersions_WhenTheNewerSafeVersionIsTooYoungAsync()
    {
        string vulnerable = VulnerableLeaf("1.0.0");
        string index = Index(
            InlinePageOf(
                id: "low",
                lower: "1.0.0",
                upper: "1.1.0",
                vulnerable,
                AgedLeaf(version: "1.1.0", age: JustTooYoung)
            )
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true, MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(
            expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", vulnerable)),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterIndexAsync_HidesVulnerableVersions_WhenTheNewerSafeVersionIsOldEnoughAsync()
    {
        string safe = AgedLeaf(version: "1.1.0", age: MinAge);
        string index = Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", VulnerableLeaf("1.0.0"), safe));

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true, MinAge = MinAge })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: Index(InlinePageOf(id: "low", lower: "1.1.0", upper: "1.1.0", safe)), actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsVulnerableVersions_WhenTheNewerSafeVersionIsAPreReleaseAsync()
    {
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0-beta", VulnerableLeaf("1.0.0"), Leaf("1.1.0-beta"))
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: index, actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_HidesVulnerablePreReleases_WhenANewerSafeStableVersionExistsAsync()
    {
        string safe = Leaf("1.0.0");
        string index = Index(
            InlinePageOf(id: "low", lower: "1.0.0-beta", upper: "1.0.0", VulnerableLeaf("1.0.0-beta"), safe)
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        Assert.Equal(expected: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.0.0", safe)), actual: filtered);
    }

    [Fact]
    public async Task FilterIndexAsync_KeepsWalkingDown_WhenAPageIsHiddenAsVulnerableForMaxVersionsAsync()
    {
        string oldest = Leaf("0.9.0");
        string newest = Leaf("2.1.0");
        string index = Index(
            InlinePageOf(id: "low", lower: "0.9.0", upper: "0.9.0", oldest),
            RemotePage(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", count: 2),
            RemotePage(uri: HIGH_PAGE_URI, lower: "2.0.0", upper: "2.1.0", count: 2)
        );
        this.Upstream(
            uri: LOW_PAGE_URI,
            json: FetchedPageOf(
                uri: LOW_PAGE_URI,
                lower: "1.0.0",
                upper: "1.1.0",
                VulnerableLeaf("1.0.0"),
                VulnerableLeaf("1.1.0")
            )
        );
        this.Upstream(
            uri: HIGH_PAGE_URI,
            json: FetchedPageOf(uri: HIGH_PAGE_URI, lower: "2.0.0", upper: "2.1.0", VulnerableLeaf("2.0.0"), newest)
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true, MaxVersions = 2 })
            .FilterIndexAsync(indexJson: index, userAgent: null, cancellationToken: this.CancellationToken());

        string highPage =
            $$"""{"@id":"{{HIGH_PAGE_URI}}","count":1,"lower":"2.1.0","upper":"2.1.0","items":[{{newest}}]}""";
        Assert.Equal(
            expected: Index(InlinePageOf(id: "low", lower: "0.9.0", upper: "0.9.0", oldest), highPage),
            actual: filtered
        );
    }

    [Fact]
    public async Task FilterPageAsync_HidesVulnerableLeaves_WhenANewerSafeVersionExistsAsync()
    {
        string vulnerable = VulnerableLeaf("1.0.0");
        string safe = Leaf("1.1.0");
        this.Upstream(
            uri: INDEX_URI,
            json: Index(InlinePageOf(id: "low", lower: "1.0.0", upper: "1.1.0", vulnerable, safe))
        );

        string? filtered = await this.CreateFilter(new() { HideVulnerable = true })
            .FilterPageAsync(
                pageJson: FetchedPageOf(uri: LOW_PAGE_URI, lower: "1.0.0", upper: "1.1.0", vulnerable, safe),
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.Equal(
            expected: FetchedPageOf(uri: LOW_PAGE_URI, lower: "1.1.0", upper: "1.1.0", safe),
            actual: filtered
        );
    }

    [Fact]
    public async Task GetHiddenVersionsAsync_ReturnsVulnerableVersionsWithANewerSafeVersionAsync()
    {
        this.Upstream(
            uri: INDEX_URI,
            json: Index(
                InlinePageOf(
                    id: "low",
                    lower: "1.0.0",
                    upper: "1.3.0",
                    VulnerableLeaf("1.0.0"),
                    VulnerableLeaf("1.1.0"),
                    Leaf("1.2.0"),
                    VulnerableLeaf("1.3.0")
                )
            )
        );

        IReadOnlySet<string>? hidden = await this.CreateFilter(new() { HideVulnerable = true })
            .GetHiddenVersionsAsync(
                indexUri: new(INDEX_URI),
                userAgent: null,
                cancellationToken: this.CancellationToken()
            );

        Assert.NotNull(hidden);

        // Sort order: ordinal, ascending
        string[] expected = ["1.0.0", "1.1.0"];
        string[] actual = [.. hidden.Order(StringComparer.Ordinal)];
        Assert.Equal(expected: expected, actual: actual);
    }

    private RegistrationIndexFilter CreateFilter(FilteringConfig config)
    {
        return new(
            filter: new(config),
            jsonDownloader: this._jsonDownloader,
            currentTimeSource: this._currentTimeSource,
            upstreamBaseUrl: UPSTREAM + "/",
            logger: this._logger
        );
    }

    private IReadOnlyList<string> HeldBackVersionsLogged()
    {
        return this._heldBackVersions;
    }

    private void CaptureHeldBackVersions()
    {
        // The logging state is pooled and cleared once the call returns, so the version is read during the call
        this._logger.When(logger =>
                logger.Log(
                    logLevel: Arg.Any<LogLevel>(),
                    eventId: Arg.Any<EventId>(),
                    state: Arg.Any<LoggerMessageState>(),
                    exception: Arg.Any<Exception?>(),
                    formatter: Arg.Any<Func<LoggerMessageState, Exception?, string>>()
                )
            )
            .Do(call =>
            {
                if (call.ArgAt<EventId>(1).Name is { } eventName)
                {
                    this._loggedEvents.Add(eventName);
                }

                if (
                    call.ArgAt<EventId>(1) is not { Name: "VersionHeldBackByAge" }
                    || call.Args()[2] is not IReadOnlyList<KeyValuePair<string, object?>> state
                )
                {
                    return;
                }

                this._heldBackVersions.AddRange(
                    state
                        .Where(pair => StringComparer.Ordinal.Equals(x: pair.Key, y: "version"))
                        .Select(pair => pair.Value)
                        .OfType<string>()
                );
            });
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

    private void UpstreamFails(string uri)
    {
        this._jsonDownloader.ReadUpstreamAsync(
                requestUri: new Uri(uri),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                useCache: true,
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new HttpRequestException("Failed to download"));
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
        return InlinePageOf(id: id, lower: lower, upper: upper, [.. versions.Select(Leaf)]);
    }

    private static string InlinePageOf(string id, string lower, string upper, params string[] leaves)
    {
        string items = string.Join(separator: ',', value: leaves);

        return $$"""{"@id":"{{INDEX_URI}}#page/{{id}}","count":{{leaves.Length}},"items":[{{items}}],"parent":"{{INDEX_URI}}","lower":"{{lower}}","upper":"{{upper}}"}""";
    }

    private static string RemotePage(string uri, string lower, string upper, int count)
    {
        return $$"""{"@id":"{{uri}}","count":{{count}},"lower":"{{lower}}","upper":"{{upper}}"}""";
    }

    private static string FetchedPage(string uri, string lower, string upper, params string[] versions)
    {
        return FetchedPageOf(uri: uri, lower: lower, upper: upper, [.. versions.Select(Leaf)]);
    }

    private static string FetchedPageOf(string uri, string lower, string upper, params string[] leaves)
    {
        string items = string.Join(separator: ',', value: leaves);

        return $$"""{"@id":"{{uri}}","count":{{leaves.Length}},"items":[{{items}}],"lower":"{{lower}}","upper":"{{upper}}"}""";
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

    private static string LeafWithStatus(string version, string status)
    {
        return $$$"""{"@id":"{{{REGISTRATION}}}/{{{version}}}.json","catalogEntry":{"id":"Example",{{{status}}},"version":"{{{version}}}"}}""";
    }

    private static string VulnerableLeaf(string version)
    {
        return LeafWithStatus(version: version, Vulnerabilities("""{"severity":"2"}"""));
    }

    private static string Vulnerabilities(string advisories)
    {
        return "\"vulnerabilities\":[" + advisories + "]";
    }

    private static string AgedLeaf(string version, in TimeSpan age)
    {
        return LeafPublishedAt(version: version, published: Published(age));
    }

    private static string LeafPublishedAt(string version, string published)
    {
        return $$$"""{"@id":"{{{REGISTRATION}}}/{{{version}}}.json","catalogEntry":{"id":"Example","published":"{{{published}}}","version":"{{{version}}}"}}""";
    }

    private static string Published(in TimeSpan age)
    {
        return (Now - age).ToString(
            format: "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'",
            formatProvider: CultureInfo.InvariantCulture
        );
    }
}
