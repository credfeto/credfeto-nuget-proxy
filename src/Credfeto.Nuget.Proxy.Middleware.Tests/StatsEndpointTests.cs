using System;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using FunFair.Test.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using Xunit;

namespace Credfeto.Nuget.Proxy.Middleware.Tests;

public sealed class StatsEndpointTests : LoggingTestBase
{
    private static readonly DateTimeOffset FixedTime = new(
        year: 2024,
        month: 6,
        day: 15,
        hour: 12,
        minute: 0,
        second: 0,
        offset: TimeSpan.Zero
    );

    private readonly IStatsReader _statsReader;

    public StatsEndpointTests(ITestOutputHelper output)
        : base(output)
    {
        this._statsReader = GetSubstitute<IStatsReader>();
        this._statsReader.GetStats(vulnerableOnly: Arg.Any<bool>(), since: Arg.Any<DateTimeOffset?>())
            .Returns(new StatsResponse(versions: [], filters: []));
    }

    private IHost BuildHost(bool enabled)
    {
        ICurrentTimeSource timeSource = GetSubstitute<ICurrentTimeSource>();
        timeSource.UtcNow().Returns(FixedTime);

        StatsConfig config = new() { Enabled = enabled };

        return new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                    services
                        .AddSingleton(this._statsReader)
                        .AddSingleton(timeSource)
                        .AddSingleton<NotFoundMiddleware>()
                        .AddLogging()
                        .AddRouting()
                );
                webBuilder.Configure(app =>
                {
                    // Same order as the server: routing, then the proxy middleware, then the mapped endpoints
                    app.UseRouting();
                    app.UseMiddleware<NotFoundMiddleware>();
                    app.UseEndpoints(endpoints => endpoints.MapStats(config));
                });
            })
            .Build();
    }

    private async Task<StatsCall> GetAsync(bool enabled, string requestUri)
    {
        CancellationToken cancellationToken = this.CancellationToken();

        using IHost host = this.BuildHost(enabled);
        await host.StartAsync(cancellationToken);

        using HttpClient client = host.GetTestClient();
        using HttpResponseMessage response = await client.GetAsync(
            requestUri: new Uri(uriString: requestUri, uriKind: UriKind.Relative),
            cancellationToken: cancellationToken
        );

        string body = await response.Content.ReadAsStringAsync(cancellationToken);

        return new(
            StatusCode: response.StatusCode,
            MediaType: response.Content.Headers.ContentType?.MediaType,
            NoStore: response.Headers.CacheControl?.NoStore ?? false,
            Body: body
        );
    }

    [DebuggerDisplay("{StatusCode}: {MediaType}")]
    private sealed record StatsCall(HttpStatusCode StatusCode, string? MediaType, bool NoStore, string Body);

    [Fact]
    public async Task GetStats_ReturnsJsonFromReader_WhenEnabledAsync()
    {
        PackageVersionStats version = new(
            PackageId: "example",
            Version: "1.2.3",
            Downloads: 3,
            FirstServed: FixedTime.AddDays(-2),
            LastServed: FixedTime,
            Status: PackageVersionStatus.Unknown,
            StatusChecked: null
        );
        PackageFilterStats filter = new(PackageId: "other", Responses: 4, VersionsRemoved: 9, LastFiltered: FixedTime);
        this._statsReader.GetStats(vulnerableOnly: false, since: null)
            .Returns(new StatsResponse(versions: [version], filters: [filter]));

        StatsCall response = await this.GetAsync(enabled: true, requestUri: StatsEndpoint.PATH);

        Assert.Equal(expected: HttpStatusCode.OK, actual: response.StatusCode);
        Assert.Equal(expected: "application/json", actual: response.MediaType);
        Assert.True(condition: response.NoStore, userMessage: "Stats must not be cached");

        using JsonDocument document = JsonDocument.Parse(response.Body);
        JsonElement root = document.RootElement;

        JsonElement servedVersion = Assert.Single(root.GetProperty("versions").EnumerateArray());
        Assert.Equal(expected: "example", actual: servedVersion.GetProperty("packageId").GetString());
        Assert.Equal(expected: "1.2.3", actual: servedVersion.GetProperty("version").GetString());
        Assert.Equal(expected: 3, actual: servedVersion.GetProperty("downloads").GetInt64());

        JsonElement filtered = Assert.Single(root.GetProperty("filters").EnumerateArray());
        Assert.Equal(expected: "other", actual: filtered.GetProperty("packageId").GetString());
        Assert.Equal(expected: 9, actual: filtered.GetProperty("versionsRemoved").GetInt64());

        this._statsReader.Received(1).GetStats(vulnerableOnly: false, since: null);
    }

    [Theory]
    [InlineData("?vulnerable=true", true, null)]
    [InlineData("?vulnerable=TRUE", true, null)]
    [InlineData("?vulnerable=false", false, null)]
    [InlineData("?days=1", false, 1)]
    [InlineData("?days=7&vulnerable=true", true, 7)]
    [InlineData("?days=36500", false, 36500)]
    public async Task GetStats_PassesFilters_WhenQueryIsValidAsync(
        string query,
        bool expectedVulnerableOnly,
        int? expectedDays
    )
    {
        DateTimeOffset? expectedSince = expectedDays is int days ? FixedTime.AddDays(-days) : null;

        StatsCall response = await this.GetAsync(enabled: true, requestUri: StatsEndpoint.PATH + query);

        Assert.Equal(expected: HttpStatusCode.OK, actual: response.StatusCode);
        this._statsReader.Received(1).GetStats(vulnerableOnly: expectedVulnerableOnly, since: expectedSince);
    }

    [Theory]
    [InlineData("?vulnerable=yes")]
    [InlineData("?vulnerable=")]
    [InlineData("?vulnerable=true&vulnerable=false")]
    [InlineData("?days=0")]
    [InlineData("?days=-1")]
    [InlineData("?days=36501")]
    [InlineData("?days=abc")]
    [InlineData("?days=%2B5")]
    [InlineData("?days=")]
    [InlineData("?days=1&days=2")]
    public async Task GetStats_ReturnsBadRequest_WhenQueryIsInvalidAsync(string query)
    {
        StatsCall response = await this.GetAsync(enabled: true, requestUri: StatsEndpoint.PATH + query);

        Assert.Equal(expected: HttpStatusCode.BadRequest, actual: response.StatusCode);
        this._statsReader.DidNotReceive().GetStats(vulnerableOnly: Arg.Any<bool>(), since: Arg.Any<DateTimeOffset?>());
    }

    [Fact]
    public async Task GetStats_IsNotMapped_WhenDisabledAsync()
    {
        StatsCall response = await this.GetAsync(enabled: false, requestUri: StatsEndpoint.PATH);

        // An unmapped path falls through to the proxy's not-found handling
        Assert.Equal(expected: HttpStatusCode.MethodNotAllowed, actual: response.StatusCode);
        this._statsReader.DidNotReceive().GetStats(vulnerableOnly: Arg.Any<bool>(), since: Arg.Any<DateTimeOffset?>());
    }
}
