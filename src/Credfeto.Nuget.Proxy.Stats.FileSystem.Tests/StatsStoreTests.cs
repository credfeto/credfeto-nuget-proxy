using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.FileSystem.Models;
using FunFair.Test.Common;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.Tests;

public sealed class StatsStoreTests : LoggingFolderCleanupTestBase
{
    private static readonly DateTimeOffset Start = new(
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
        severity: VulnerabilitySeverity.High,
        sameMajorSafeVersionAvailable: true
    );

    private static readonly PackageVersionStatus SafeStatus = new(
        listed: true,
        deprecated: false,
        vulnerable: false,
        severity: null,
        sameMajorSafeVersionAvailable: null
    );

    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly string _statsFolder;

    public StatsStoreTests(ITestOutputHelper output)
        : base(output)
    {
        this._currentTimeSource = GetSubstitute<ICurrentTimeSource>();
        this._currentTimeSource.UtcNow().Returns(Start);
        this._statsFolder = Path.Combine(path1: this.TempFolder, path2: "stats");
    }

    private string StatsFile => Path.Combine(path1: this._statsFolder, path2: StatsStore.FILE_NAME);

    private StatsStore CreateUnloadedStore(bool enabled = true, string? folder = null)
    {
        ProxyServerConfig config = new()
        {
            UpstreamUrls = ["https://api.nuget.org/v3/index.json"],
            PublicUrl = new("https://nuget.example.org"),
            Metadata = Path.Combine(path1: this.TempFolder, path2: "metadata"),
            Packages = Path.Combine(path1: this.TempFolder, path2: "packages"),
            Stats = new() { Enabled = enabled, Path = folder ?? this._statsFolder },
        };

        return new(
            config: Options.Create(config),
            currentTimeSource: this._currentTimeSource,
            logger: this.GetTypedLogger<StatsStore>()
        );
    }

    private async ValueTask<StatsStore> CreateStoreAsync(bool enabled = true, string? folder = null)
    {
        StatsStore store = this.CreateUnloadedStore(enabled: enabled, folder: folder);

        await store.LoadAsync(this.CancellationToken());

        return store;
    }

    private void SetNow(in DateTimeOffset now)
    {
        this._currentTimeSource.UtcNow().Returns(now);
    }

    [Fact]
    public async Task RecordServed_SameVersionTwice_CountsBothDownloadsWithFirstAndLastServedAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        store.RecordServed(packageId: "Example.Package", version: "1.0.0-Beta");
        DateTimeOffset later = Start.AddHours(2);
        this.SetNow(later);
        store.RecordServed(packageId: "example.package", version: "1.0.0-beta");

        PackageVersionStats stats = Assert.Single(store.GetStats(vulnerableOnly: false, since: null).Versions);
        Assert.Equal(expected: "example.package", actual: stats.PackageId);
        Assert.Equal(expected: "1.0.0-beta", actual: stats.Version);
        Assert.Equal(expected: 2, actual: stats.Downloads);
        Assert.Equal(expected: Start, actual: stats.FirstServed);
        Assert.Equal(expected: later, actual: stats.LastServed);
        Assert.Equal(expected: PackageVersionStatus.Unknown, actual: stats.Status);
        Assert.Null(stats.StatusChecked);
    }

    [Fact]
    public async Task RecordServed_DifferentVersions_AreSortedByPackageThenVersionAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        store.RecordServed(packageId: "zeta", version: "1.0.0");
        store.RecordServed(packageId: "alpha", version: "2.0.0");
        store.RecordServed(packageId: "alpha", version: "1.0.0");

        IReadOnlyList<PackageVersionStats> versions = store.GetStats(vulnerableOnly: false, since: null).Versions;

        Assert.Collection(
            versions,
            static item => Assert.Equal(expected: ("alpha", "1.0.0"), actual: (item.PackageId, item.Version)),
            static item => Assert.Equal(expected: ("alpha", "2.0.0"), actual: (item.PackageId, item.Version)),
            static item => Assert.Equal(expected: ("zeta", "1.0.0"), actual: (item.PackageId, item.Version))
        );
    }

    [Fact]
    public async Task RecordFiltered_AccumulatesResponsesAndVersionsRemovedAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        store.RecordFiltered(packageId: "Example.Package", versionsRemoved: 3);
        DateTimeOffset later = Start.AddMinutes(5);
        this.SetNow(later);
        store.RecordFiltered(packageId: "example.package", versionsRemoved: 4);

        PackageFilterStats stats = Assert.Single(store.GetStats(vulnerableOnly: false, since: null).Filters);
        Assert.Equal(expected: "example.package", actual: stats.PackageId);
        Assert.Equal(expected: 2, actual: stats.Responses);
        Assert.Equal(expected: 7, actual: stats.VersionsRemoved);
        Assert.Equal(expected: later, actual: stats.LastFiltered);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task RecordFiltered_NothingRemoved_IsNotCountedAsync(int versionsRemoved)
    {
        StatsStore store = await this.CreateStoreAsync();

        store.RecordFiltered(packageId: "example.package", versionsRemoved: versionsRemoved);

        Assert.Empty(store.GetStats(vulnerableOnly: false, since: null).Filters);
    }

    [Fact]
    public async Task RecordFiltered_FilteredPackagesAreSortedByPackageAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        store.RecordFiltered(packageId: "zeta", versionsRemoved: 1);
        store.RecordFiltered(packageId: "alpha", versionsRemoved: 1);

        Assert.Collection(
            store.GetStats(vulnerableOnly: false, since: null).Filters,
            static item => Assert.Equal(expected: "alpha", actual: item.PackageId),
            static item => Assert.Equal(expected: "zeta", actual: item.PackageId)
        );
    }

    [Fact]
    public async Task Disabled_RecordsNothingAndWritesNothingAsync()
    {
        StatsStore store = await this.CreateStoreAsync(enabled: false);

        store.RecordServed(packageId: "example.package", version: "1.0.0");
        store.RecordFiltered(packageId: "example.package", versionsRemoved: 2);
        await store.FlushAsync(this.CancellationToken());

        Assert.False(condition: store.Enabled, userMessage: "Store should report it is disabled");
        StatsResponse stats = store.GetStats(vulnerableOnly: false, since: null);
        Assert.Empty(stats.Versions);
        Assert.Empty(stats.Filters);
        Assert.False(
            condition: Directory.Exists(this._statsFolder),
            userMessage: "Disabled store must not create its folder"
        );
    }

    [Fact]
    public async Task GetStats_VulnerableOnly_ReturnsOnlyVulnerableVersionsAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "bad", version: "1.0.0");
        store.RecordServed(packageId: "good", version: "1.0.0");
        store.RecordServed(packageId: "unknown", version: "1.0.0");

        store.SetStatus(
            check: new(PackageId: "bad", Versions: ["1.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal)
            {
                ["1.0.0"] = VulnerableStatus,
            },
            checkedAt: Start
        );
        store.SetStatus(
            check: new(PackageId: "good", Versions: ["1.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal) { ["1.0.0"] = SafeStatus },
            checkedAt: Start
        );

        PackageVersionStats stats = Assert.Single(store.GetStats(vulnerableOnly: true, since: null).Versions);
        Assert.Equal(expected: "bad", actual: stats.PackageId);
        Assert.Equal(expected: VulnerableStatus, actual: stats.Status);
        Assert.Equal(expected: 3, actual: store.GetStats(vulnerableOnly: false, since: null).Versions.Count);
    }

    [Fact]
    public async Task GetStats_Since_ExcludesEntriesLastSeenBeforeTheWindowAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "old", version: "1.0.0");
        store.RecordFiltered(packageId: "old", versionsRemoved: 1);

        DateTimeOffset later = Start.AddDays(10);
        this.SetNow(later);
        store.RecordServed(packageId: "new", version: "1.0.0");
        store.RecordFiltered(packageId: "new", versionsRemoved: 1);

        StatsResponse windowed = store.GetStats(vulnerableOnly: false, since: later);

        Assert.Equal(expected: "new", actual: Assert.Single(windowed.Versions).PackageId);
        Assert.Equal(expected: "new", actual: Assert.Single(windowed.Filters).PackageId);

        StatsResponse inclusive = store.GetStats(vulnerableOnly: false, since: Start);
        Assert.Equal(expected: 2, actual: inclusive.Versions.Count);
        Assert.Equal(expected: 2, actual: inclusive.Filters.Count);
    }

    [Fact]
    public async Task RecordServed_AtCapacity_IgnoresNewVersionsButStillCountsExistingOnesAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        for (int index = 0; index < StatsStore.MAX_ENTRIES; ++index)
        {
            store.RecordServed(
                packageId: "package",
                version: "1.0." + index.ToString(System.Globalization.CultureInfo.InvariantCulture)
            );
        }

        store.RecordServed(packageId: "overflow", version: "1.0.0");
        store.RecordServed(packageId: "package", version: "1.0.0");

        IReadOnlyList<PackageVersionStats> versions = store.GetStats(vulnerableOnly: false, since: null).Versions;
        Assert.Equal(expected: StatsStore.MAX_ENTRIES, actual: versions.Count);
        Assert.DoesNotContain(versions, static item => StringComparer.Ordinal.Equals(x: item.PackageId, y: "overflow"));
        Assert.Contains(versions, static item =>
            StringComparer.Ordinal.Equals(x: item.Version, y: "1.0.0") && item.Downloads == 2
        );
    }

    [Fact]
    public async Task RecordFiltered_AtCapacity_IgnoresNewPackagesButStillCountsExistingOnesAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        for (int index = 0; index < StatsStore.MAX_ENTRIES; ++index)
        {
            store.RecordFiltered(
                packageId: "package" + index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                versionsRemoved: 1
            );
        }

        store.RecordFiltered(packageId: "overflow", versionsRemoved: 1);
        store.RecordFiltered(packageId: "package0", versionsRemoved: 1);

        IReadOnlyList<PackageFilterStats> filters = store.GetStats(vulnerableOnly: false, since: null).Filters;
        Assert.Equal(expected: StatsStore.MAX_ENTRIES, actual: filters.Count);
        Assert.DoesNotContain(filters, static item => StringComparer.Ordinal.Equals(x: item.PackageId, y: "overflow"));
        Assert.Contains(filters, static item =>
            StringComparer.Ordinal.Equals(x: item.PackageId, y: "package0") && item.Responses == 2
        );
    }

    [Fact]
    public async Task PendingStatusChecks_NewVersions_AreGroupedByPackageAndLimitedAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "beta", version: "2.0.0");
        store.RecordServed(packageId: "beta", version: "1.0.0");
        store.RecordServed(packageId: "alpha", version: "1.0.0");
        store.RecordServed(packageId: "gamma", version: "1.0.0");

        IReadOnlyList<PendingStatusCheck> pending = store.PendingStatusChecks(now: Start, maxPackages: 2);

        Assert.Collection(
            pending,
            static item =>
            {
                Assert.Equal(expected: "alpha", actual: item.PackageId);
                Assert.Equal(expected: ["1.0.0"], actual: item.Versions);
            },
            static item =>
            {
                Assert.Equal(expected: "beta", actual: item.PackageId);
                Assert.Equal(expected: ["1.0.0", "2.0.0"], actual: item.Versions);
            }
        );
    }

    [Fact]
    public async Task PendingStatusChecks_KnownStatus_IsRefreshedAfterADayAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "known", version: "1.0.0");
        store.SetStatus(
            check: new(PackageId: "known", Versions: ["1.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal) { ["1.0.0"] = SafeStatus },
            checkedAt: Start
        );

        Assert.Empty(store.PendingStatusChecks(now: Start.AddHours(23), maxPackages: 10));
        Assert.Single(store.PendingStatusChecks(now: Start.AddHours(24), maxPackages: 10));
    }

    [Fact]
    public async Task PendingStatusChecks_UnknownStatus_IsRetriedAfterAnHourAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "unknown", version: "1.0.0");
        store.SetStatus(
            check: new(PackageId: "unknown", Versions: ["1.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal),
            checkedAt: Start
        );

        Assert.Empty(store.PendingStatusChecks(now: Start.AddMinutes(59), maxPackages: 10));
        Assert.Single(store.PendingStatusChecks(now: Start.AddHours(1), maxPackages: 10));
    }

    [Fact]
    public async Task SetStatus_VersionMissingFromLookup_IsRecordedAsUnknownAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");
        store.RecordServed(packageId: "example", version: "2.0.0");
        store.SetStatus(
            check: new(PackageId: "example", Versions: ["1.0.0", "2.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal)
            {
                ["1.0.0"] = VulnerableStatus,
            },
            checkedAt: Start
        );

        DateTimeOffset later = Start.AddDays(2);
        store.SetStatus(
            check: new(PackageId: "example", Versions: ["1.0.0", "2.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal) { ["2.0.0"] = SafeStatus },
            checkedAt: later
        );

        IReadOnlyList<PackageVersionStats> versions = store.GetStats(vulnerableOnly: false, since: null).Versions;
        Assert.Collection(
            versions,
            item =>
            {
                Assert.Equal(expected: PackageVersionStatus.Unknown, actual: item.Status);
                Assert.Equal(expected: later, actual: item.StatusChecked);
            },
            item =>
            {
                Assert.Equal(expected: SafeStatus, actual: item.Status);
                Assert.Equal(expected: later, actual: item.StatusChecked);
            }
        );
    }

    [Fact]
    public async Task SetStatus_VersionNotRecorded_IsIgnoredAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        store.SetStatus(
            check: new(PackageId: "example", Versions: ["1.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal) { ["1.0.0"] = SafeStatus },
            checkedAt: Start
        );

        Assert.Empty(store.GetStats(vulnerableOnly: false, since: null).Versions);
    }

    [Fact]
    public async Task FlushAsync_ThenRestart_KeepsEveryRecordedValueAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");
        store.RecordServed(packageId: "example", version: "1.0.0");
        store.RecordFiltered(packageId: "example", versionsRemoved: 3);
        store.SetStatus(
            check: new(PackageId: "example", Versions: ["1.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal)
            {
                ["1.0.0"] = VulnerableStatus,
            },
            checkedAt: Start
        );
        StatsResponse before = store.GetStats(vulnerableOnly: false, since: null);

        await store.FlushAsync(cancellationToken);

        StatsStore restarted = await this.CreateStoreAsync();
        StatsResponse after = restarted.GetStats(vulnerableOnly: false, since: null);

        Assert.Equal(expected: before.Versions, actual: after.Versions);
        Assert.Equal(expected: before.Filters, actual: after.Filters);
        Assert.Equal(expected: 2, actual: Assert.Single(after.Versions).Downloads);
    }

    [Fact]
    public async Task FlushAsync_WritesSchemaVersionAndSeverityAsTextAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");
        store.SetStatus(
            check: new(PackageId: "example", Versions: ["1.0.0"]),
            statuses: new Dictionary<string, PackageVersionStatus>(StringComparer.Ordinal)
            {
                ["1.0.0"] = VulnerableStatus,
            },
            checkedAt: Start
        );

        await store.FlushAsync(cancellationToken);

        string json = await File.ReadAllTextAsync(path: this.StatsFile, cancellationToken: cancellationToken);
        Assert.Contains(
            expectedSubstring: "\"schemaVersion\":1",
            actualString: json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.Contains(
            expectedSubstring: "\"severity\":\"High\"",
            actualString: json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.Single(Directory.GetFiles(this._statsFolder));
    }

    [Fact]
    public async Task FlushAsync_NothingChanged_DoesNotWriteAsync()
    {
        StatsStore store = await this.CreateStoreAsync();

        await store.FlushAsync(this.CancellationToken());

        Assert.False(
            condition: File.Exists(this.StatsFile),
            userMessage: "No file should be written when nothing was recorded"
        );
    }

    [Fact]
    public async Task FlushAsync_AfterAFailedWrite_RetriesOnTheNextFlushAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");

        File.SetUnixFileMode(path: this._statsFolder, mode: UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            await store.FlushAsync(cancellationToken);
        }
        finally
        {
            File.SetUnixFileMode(
                path: this._statsFolder,
                mode: UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            );
        }

        Assert.False(condition: File.Exists(this.StatsFile), userMessage: "The write should have failed");

        await store.FlushAsync(cancellationToken);

        Assert.True(condition: File.Exists(this.StatsFile), userMessage: "The failed write should be retried");
    }

    [Fact]
    public async Task FlushAsync_AfterACancelledWrite_SavesOnTheNextFlushAsync()
    {
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");

        using (CancellationTokenSource cancelled = new())
        {
            await cancelled.CancelAsync();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.FlushAsync(cancelled.Token).AsTask());
        }

        Assert.False(condition: File.Exists(this.StatsFile), userMessage: "The cancelled write should not save");

        await store.FlushAsync(this.CancellationToken());

        Assert.True(condition: File.Exists(this.StatsFile), userMessage: "The cancelled write should be retried");
        Assert.Single(Directory.GetFiles(this._statsFolder));
    }

    [Fact]
    public async Task FlushAsync_TempFileCannotBeCleanedUp_StillReportsTheFailedWriteAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");

        // A file where the stats folder should be makes both creating and deleting the temp file fail
        Directory.Delete(path: this._statsFolder, recursive: true);
        await File.WriteAllTextAsync(
            path: this._statsFolder,
            contents: "not a folder",
            cancellationToken: cancellationToken
        );

        await store.FlushAsync(cancellationToken);

        File.Delete(this._statsFolder);
        _ = Directory.CreateDirectory(this._statsFolder);

        await store.FlushAsync(cancellationToken);

        Assert.True(condition: File.Exists(this.StatsFile), userMessage: "The failed write should be retried");
    }

    [Fact]
    public async Task Load_PreviousSchemaVersionFile_KeepsEveryValueAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        _ = Directory.CreateDirectory(this._statsFolder);
        File.Copy(
            sourceFileName: Path.Combine(path1: AppContext.BaseDirectory, path2: "TestData", path3: "stats-v1.json"),
            destFileName: this.StatsFile
        );

        StatsStore store = await this.CreateStoreAsync();
        StatsResponse stats = store.GetStats(vulnerableOnly: false, since: null);

        Assert.Collection(stats.Versions, AssertUncheckedVersionFromV1File, AssertVulnerableVersionFromV1File);
        AssertFilterFromV1File(Assert.Single(stats.Filters));

        // A loaded store stays writable: new data is added to, not substituted for, what was loaded
        store.RecordServed(packageId: "example.vulnerable", version: "1.2.3");
        await store.FlushAsync(cancellationToken);

        StatsStore restarted = await this.CreateStoreAsync();
        StatsResponse reloaded = restarted.GetStats(vulnerableOnly: false, since: null);
        Assert.Equal(expected: 2, actual: reloaded.Versions.Count);
        Assert.Equal(expected: 43, actual: reloaded.Versions[1].Downloads);
        Assert.Single(reloaded.Filters);
    }

    private static DateTimeOffset ParseTimestamp(string value)
    {
        return DateTimeOffset.Parse(input: value, formatProvider: CultureInfo.InvariantCulture);
    }

    private static void AssertUncheckedVersionFromV1File(PackageVersionStats item)
    {
        Assert.Equal(expected: "example.unchecked", actual: item.PackageId);
        Assert.Equal(expected: "2.0.0", actual: item.Version);
        Assert.Equal(expected: 7, actual: item.Downloads);
        Assert.Equal(expected: ParseTimestamp("2026-01-10T00:00:00+00:00"), actual: item.FirstServed);
        Assert.Equal(expected: ParseTimestamp("2026-01-11T00:00:00+00:00"), actual: item.LastServed);
        Assert.Equal(expected: PackageVersionStatus.Unknown, actual: item.Status);
        Assert.Null(item.StatusChecked);
    }

    private static void AssertVulnerableVersionFromV1File(PackageVersionStats item)
    {
        Assert.Equal(expected: "example.vulnerable", actual: item.PackageId);
        Assert.Equal(expected: "1.2.3", actual: item.Version);
        Assert.Equal(expected: 42, actual: item.Downloads);
        Assert.Equal(expected: ParseTimestamp("2026-01-02T03:04:05+00:00"), actual: item.FirstServed);
        Assert.Equal(expected: ParseTimestamp("2026-02-03T04:05:06+00:00"), actual: item.LastServed);
        Assert.Equal(expected: VulnerableStatus, actual: item.Status);
        Assert.Equal(expected: ParseTimestamp("2026-02-03T05:00:00+00:00"), actual: item.StatusChecked);
    }

    private static void AssertFilterFromV1File(PackageFilterStats filter)
    {
        Assert.Equal(expected: "example.filtered", actual: filter.PackageId);
        Assert.Equal(expected: 5, actual: filter.Responses);
        Assert.Equal(expected: 12, actual: filter.VersionsRemoved);
        Assert.Equal(expected: ParseTimestamp("2026-02-01T10:00:00+00:00"), actual: filter.LastFiltered);
    }

    [Theory]
    [InlineData("this is not json")]
    [InlineData("""{"schemaVersion":2,"versions":[]}""")]
    [InlineData("""{"versions":[]}""")]
    [InlineData("null")]
    [InlineData("""{"schemaVersion":1,"versions":[{}]}""")]
    [InlineData("""{"schemaVersion":1,"versions":[null]}""")]
    [InlineData("""{"schemaVersion":1,"versions":[{"packageId":"example"}]}""")]
    [InlineData("""{"schemaVersion":1,"versions":[{"version":"1.0.0"}]}""")]
    [InlineData("""{"schemaVersion":1,"filters":[{}]}""")]
    [InlineData("""{"schemaVersion":1,"filters":[null]}""")]
    public async Task Load_UnreadableOrUnsupportedFile_IsNeverOverwrittenAsync(string content)
    {
        CancellationToken cancellationToken = this.CancellationToken();
        _ = Directory.CreateDirectory(this._statsFolder);
        await File.WriteAllTextAsync(path: this.StatsFile, contents: content, cancellationToken: cancellationToken);

        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example", version: "1.0.0");
        await store.FlushAsync(cancellationToken);

        string after = await File.ReadAllTextAsync(path: this.StatsFile, cancellationToken: cancellationToken);
        Assert.Equal(expected: content, actual: after);

        // Recording still works in memory so the endpoint keeps reporting this run's downloads
        Assert.Single(store.GetStats(vulnerableOnly: false, since: null).Versions);
    }

    [Fact]
    public async Task Load_FolderCannotBeCreated_RecordsInMemoryWithoutWritingAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        string blocker = Path.Combine(path1: this.TempFolder, path2: "blocker");
        await File.WriteAllTextAsync(path: blocker, contents: "not a folder", cancellationToken: cancellationToken);
        string folder = Path.Combine(path1: blocker, path2: "stats");

        StatsStore store = await this.CreateStoreAsync(folder: folder);
        store.RecordServed(packageId: "example", version: "1.0.0");
        await store.FlushAsync(cancellationToken);

        Assert.Single(store.GetStats(vulnerableOnly: false, since: null).Versions);
        Assert.False(condition: Directory.Exists(folder), userMessage: "The stats folder cannot exist under a file");
    }

    private void CopyV1StatsFile()
    {
        _ = Directory.CreateDirectory(this._statsFolder);
        File.Copy(
            sourceFileName: Path.Combine(path1: AppContext.BaseDirectory, path2: "TestData", path3: "stats-v1.json"),
            destFileName: this.StatsFile
        );
    }

    [Fact]
    public async Task FlushAsync_BeforeLoad_DoesNotOverwriteTheSavedFileAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        this.CopyV1StatsFile();
        string saved = await File.ReadAllTextAsync(path: this.StatsFile, cancellationToken: cancellationToken);

        StatsStore store = this.CreateUnloadedStore();
        store.RecordServed(packageId: "example", version: "1.0.0");
        await store.FlushAsync(cancellationToken);

        string after = await File.ReadAllTextAsync(path: this.StatsFile, cancellationToken: cancellationToken);
        Assert.Equal(expected: saved, actual: after);
    }

    [Fact]
    public async Task LoadAsync_CalledAgain_KeepsValuesRecordedSinceTheFirstLoadAsync()
    {
        this.CopyV1StatsFile();

        StatsStore store = await this.CreateStoreAsync();
        store.RecordServed(packageId: "example.vulnerable", version: "1.2.3");

        await store.LoadAsync(this.CancellationToken());

        IReadOnlyList<PackageVersionStats> versions = store.GetStats(vulnerableOnly: false, since: null).Versions;
        Assert.Equal(expected: 43, actual: versions[1].Downloads);
    }
}
