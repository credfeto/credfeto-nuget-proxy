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
using Xunit;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.Tests;

public sealed class StatsWorkerTests : LoggingFolderCleanupTestBase
{
    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly string _statsFolder;

    public StatsWorkerTests(ITestOutputHelper output)
        : base(output)
    {
        this._currentTimeSource = GetSubstitute<ICurrentTimeSource>();
        this._currentTimeSource.UtcNow()
            .Returns(
                new DateTimeOffset(year: 2026, month: 3, day: 1, hour: 12, minute: 0, second: 0, offset: TimeSpan.Zero)
            );
        this._statsFolder = Path.Combine(path1: this.TempFolder, path2: "stats");
    }

    private string StatsFile => Path.Combine(path1: this._statsFolder, path2: StatsStore.FILE_NAME);

    private StatsWorker CreateWorker(StatsStore store, IPackageStatusLookup? packageStatusLookup = null)
    {
        StatsProcessor processor = new(
            store: store,
            packageStatusLookup: packageStatusLookup ?? GetSubstitute<IPackageStatusLookup>(),
            currentTimeSource: this._currentTimeSource,
            logger: this.GetTypedLogger<StatsProcessor>()
        );

        return new(store: store, processor: processor);
    }

    private StatsStore CreateStore(bool enabled)
    {
        ProxyServerConfig config = new()
        {
            Stats = new() { Enabled = enabled, Path = this._statsFolder },
        };

        return new(
            config: Options.Create(config),
            currentTimeSource: this._currentTimeSource,
            logger: this.GetTypedLogger<StatsStore>()
        );
    }

    [Fact]
    public async Task StopAsync_SavesStatsRecordedSinceTheLastPassAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = this.CreateStore(enabled: true);
        using StatsWorker worker = this.CreateWorker(store);

        await worker.StartAsync(cancellationToken);
        store.RecordServed(packageId: "example", version: "1.0.0");
        await worker.StopAsync(cancellationToken);

        Assert.True(condition: File.Exists(this.StatsFile), userMessage: "Stopping the worker should save the stats");
    }

    [Fact]
    public async Task Running_EachTick_LooksUpPendingVersionsAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = this.CreateStore(enabled: true);
        IPackageStatusLookup packageStatusLookup = GetSubstitute<IPackageStatusLookup>();
        TaskCompletionSource lookedUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
        packageStatusLookup
            .LookupAsync(
                packageId: "example",
                versions: Arg.Any<IReadOnlyList<string>>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(
                IReadOnlyDictionary<string, PackageVersionStatus> (_) =>
                {
                    lookedUp.TrySetResult();

                    return new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal);
                }
            );
        using StatsWorker worker = this.CreateWorker(store: store, packageStatusLookup: packageStatusLookup);

        store.RecordServed(packageId: "example", version: "1.0.0");
        await worker.StartAsync(cancellationToken);

        // The worker ticks every few seconds; a pass looks up every version served since the last one
        await lookedUp.Task.WaitAsync(timeout: TimeSpan.FromSeconds(30), cancellationToken: cancellationToken);

        await worker.StopAsync(cancellationToken);

        Assert.True(
            condition: lookedUp.Task.IsCompletedSuccessfully,
            userMessage: "A tick should look up the served version"
        );
    }

    [Fact]
    public async Task StopAsync_EndsWithoutFaultingAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = this.CreateStore(enabled: true);
        using StatsWorker worker = this.CreateWorker(store);

        await worker.StartAsync(cancellationToken);
        await worker.StopAsync(cancellationToken);

        Task? executeTask = worker.ExecuteTask;
        Assert.NotNull(executeTask);
        Assert.True(
            condition: executeTask.IsCompletedSuccessfully,
            userMessage: "Stopping is a normal shutdown, not a cancelled or faulted run"
        );
    }

    [Fact]
    public async Task StartAsync_LoadsTheSavedStatsAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        _ = Directory.CreateDirectory(this._statsFolder);
        File.Copy(
            sourceFileName: Path.Combine(path1: AppContext.BaseDirectory, path2: "TestData", path3: "stats-v1.json"),
            destFileName: this.StatsFile
        );
        StatsStore store = this.CreateStore(enabled: true);
        using StatsWorker worker = this.CreateWorker(store);

        await worker.StartAsync(cancellationToken);

        Assert.Equal(expected: 2, actual: store.GetStats(vulnerableOnly: false, since: null).Versions.Count);

        await worker.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task StartAsync_Disabled_CompletesWithoutRunningAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = this.CreateStore(enabled: false);
        using StatsWorker worker = this.CreateWorker(store);

        await worker.StartAsync(cancellationToken);

        Task? executeTask = worker.ExecuteTask;
        Assert.NotNull(executeTask);

        // ExecuteAsync runs on a background thread, so give it a moment; an enabled worker would wait for cancellation instead
        await executeTask.WaitAsync(timeout: TimeSpan.FromSeconds(2), cancellationToken: cancellationToken);
        Assert.True(
            condition: executeTask.IsCompletedSuccessfully,
            userMessage: "A disabled worker should finish without being stopped"
        );

        await worker.StopAsync(cancellationToken);
    }
}
