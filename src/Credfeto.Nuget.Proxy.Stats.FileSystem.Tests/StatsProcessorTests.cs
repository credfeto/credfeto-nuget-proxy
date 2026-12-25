using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using FunFair.Test.Common;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.Tests;

public sealed class StatsProcessorTests : LoggingFolderCleanupTestBase
{
    private static readonly DateTimeOffset Now = new(
        year: 2026,
        month: 3,
        day: 1,
        hour: 12,
        minute: 0,
        second: 0,
        offset: TimeSpan.Zero
    );

    private static readonly PackageVersionStatus VulnerableStatus = new(
        listed: true,
        deprecated: false,
        vulnerable: true,
        severity: VulnerabilitySeverity.Critical,
        sameMajorSafeVersionAvailable: false
    );

    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly IPackageStatusLookup _packageStatusLookup;
    private readonly string _statsFolder;

    public StatsProcessorTests(ITestOutputHelper output)
        : base(output)
    {
        this._currentTimeSource = GetSubstitute<ICurrentTimeSource>();
        this._currentTimeSource.UtcNow().Returns(Now);
        this._packageStatusLookup = GetSubstitute<IPackageStatusLookup>();
        this._statsFolder = Path.Combine(path1: this.TempFolder, path2: "stats");
    }

    private async ValueTask<StatsStore> CreateStoreAsync(bool enabled = true)
    {
        ProxyServerConfig config = new()
        {
            Stats = new() { Enabled = enabled, Path = this._statsFolder },
        };

        StatsStore store = new(
            config: Options.Create(config),
            currentTimeSource: this._currentTimeSource,
            logger: this.GetTypedLogger<StatsStore>()
        );

        await store.LoadAsync(this.CancellationToken());

        return store;
    }

    private StatsProcessor CreateProcessor(StatsStore store)
    {
        return new(
            store: store,
            packageStatusLookup: this._packageStatusLookup,
            currentTimeSource: this._currentTimeSource,
            logger: this.GetTypedLogger<StatsProcessor>()
        );
    }

    [Fact]
    public async Task ProcessAsync_LooksUpPendingVersionsAndSavesTheirStatusAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");
        this._packageStatusLookup.LookupAsync(
                packageId: "example",
                versions: Arg.Is<IReadOnlyList<string>>(static v =>
                    v.Count == 1 && StringComparer.Ordinal.Equals(x: v[0], y: "1.0.0")
                ),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(
                new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal) { ["1.0.0"] = VulnerableStatus }
            );

        await this.CreateProcessor(store).ProcessAsync(cancellationToken);

        PackageVersionStats stats = Assert.Single(store.GetStats(vulnerableOnly: true, since: null).Versions);
        Assert.Equal(expected: VulnerableStatus, actual: stats.Status);
        Assert.Equal(expected: Now, actual: stats.StatusChecked);
        Assert.True(
            condition: File.Exists(Path.Combine(path1: this._statsFolder, path2: StatsStore.FILE_NAME)),
            userMessage: "Each pass should save the store"
        );
        Assert.Empty(store.PendingStatusChecks(now: Now, maxPackages: 10));
    }

    [Fact]
    public async Task ProcessAsync_LooksUpAtMostTheConfiguredNumberOfPackagesAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();

        for (int index = 0; index <= StatsProcessor.MAX_PACKAGES_PER_PASS; ++index)
        {
            store.RecordServed(
                packageId: "package" + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                version: "1.0.0"
            );
        }

        this._packageStatusLookup.LookupAsync(
                packageId: Arg.Any<string>(),
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal));

        await this.CreateProcessor(store).ProcessAsync(cancellationToken);

        await this
            ._packageStatusLookup.Received(StatsProcessor.MAX_PACKAGES_PER_PASS)
            .LookupAsync(
                packageId: Arg.Any<string>(),
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        Assert.Single(store.PendingStatusChecks(now: Now, maxPackages: 100));
    }

    [Fact]
    public async Task ProcessAsync_LookupFails_LeavesStatusUnknownAndCarriesOnAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "broken", version: "1.0.0");
        store.RecordServed(packageId: "working", version: "1.0.0");
        this._packageStatusLookup.LookupAsync(
                packageId: "broken",
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new InvalidOperationException("upstream is down"));
        this._packageStatusLookup.LookupAsync(
                packageId: "working",
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(
                new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal) { ["1.0.0"] = VulnerableStatus }
            );

        await this.CreateProcessor(store).ProcessAsync(cancellationToken);

        Assert.Collection(
            store.GetStats(vulnerableOnly: false, since: null).Versions,
            static item =>
            {
                Assert.Equal(expected: "broken", actual: item.PackageId);
                Assert.Equal(expected: PackageVersionStatus.Unknown, actual: item.Status);
                Assert.Equal(expected: Now, actual: item.StatusChecked);
            },
            static item =>
            {
                Assert.Equal(expected: "working", actual: item.PackageId);
                Assert.Equal(expected: VulnerableStatus, actual: item.Status);
            }
        );
    }

    [Fact]
    public async Task ProcessAsync_Cancelled_PropagatesTheCancellationAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");
        this._packageStatusLookup.LookupAsync(
                packageId: Arg.Any<string>(),
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new OperationCanceledException());

        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await this.CreateProcessor(store).ProcessAsync(cancelled.Token)
        );
    }

    [Fact]
    public async Task ProcessAsync_LookupTimesOut_LeavesStatusUnknownAndCarriesOnAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");

        // HttpClient reports a request timeout as a TaskCanceledException even though the caller did not cancel
        this._packageStatusLookup.LookupAsync(
                packageId: Arg.Any<string>(),
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .ThrowsAsync(new TaskCanceledException("The request timed out"));

        await this.CreateProcessor(store).ProcessAsync(cancellationToken);

        PackageVersionStats item = Assert.Single(store.GetStats(vulnerableOnly: false, since: null).Versions);
        Assert.Equal(expected: PackageVersionStatus.Unknown, actual: item.Status);
        Assert.Equal(expected: Now, actual: item.StatusChecked);
    }

    [Fact]
    public async Task ProcessAsync_Disabled_DoesNotLookUpAnythingAsync()
    {
        StatsStore store = await this.CreateStoreAsync(enabled: false);

        await this.CreateProcessor(store).ProcessAsync(this.CancellationToken());

        await this
            ._packageStatusLookup.DidNotReceive()
            .LookupAsync(
                packageId: Arg.Any<string>(),
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
        this._currentTimeSource.DidNotReceive().UtcNow();
    }
}
