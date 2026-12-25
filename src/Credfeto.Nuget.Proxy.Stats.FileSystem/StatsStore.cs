using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.FileSystem.Json;
using Credfeto.Nuget.Proxy.Stats.FileSystem.LoggingExtensions;
using Credfeto.Nuget.Proxy.Stats.FileSystem.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem;

public sealed class StatsStore : IStatsRecorder, IStatsReader
{
    public const int CURRENT_SCHEMA_VERSION = 1;
    public const string FILE_NAME = "stats.json";

    // Each entry comes from a request the proxy actually served, so this only stops unbounded growth from a pathological client
    public const int MAX_ENTRIES = 100_000;

    private static readonly TimeSpan UnknownStatusRetry = TimeSpan.FromHours(1);
    private static readonly TimeSpan KnownStatusRefresh = TimeSpan.FromHours(24);

    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly string _fileName;
    private readonly Dictionary<string, FilterEntry> _filters;
    private readonly string _folder;
    private readonly ILogger<StatsStore> _logger;
    private readonly Lock _sync;
    private readonly Dictionary<VersionKey, VersionEntry> _versions;

    private bool _dirty;
    private bool _loaded;

    // Stays false until a load succeeds, so a file that could not be read is never overwritten
    private bool _writable;

    public StatsStore(
        IOptions<ProxyServerConfig> config,
        ICurrentTimeSource currentTimeSource,
        ILogger<StatsStore> logger
    )
    {
        this._currentTimeSource = currentTimeSource;
        this._logger = logger;
        this._sync = new();
        this._versions = [];
        this._filters = [with(StringComparer.Ordinal)];

        StatsConfig stats = config.Value.Stats;
        this.Enabled = stats.Enabled;
        this._folder = stats.Path;
        this._fileName = Path.Combine(path1: stats.Path, path2: FILE_NAME);
    }

    public bool Enabled { get; }

    public void RecordServed(string packageId, string version)
    {
        if (!this.Enabled)
        {
            return;
        }

        DateTimeOffset now = this._currentTimeSource.UtcNow();
        VersionKey key = new(PackageId: Normalise(packageId), Version: Normalise(version));

        lock (this._sync)
        {
            if (this._versions.TryGetValue(key: key, out VersionEntry? entry))
            {
                ++entry.Downloads;
                entry.LastServed = now;
            }
            else if (this._versions.Count < MAX_ENTRIES)
            {
                this._versions.Add(key: key, new(downloads: 1, firstServed: now, lastServed: now));
            }
            else
            {
                return;
            }

            this._dirty = true;
        }
    }

    public void RecordFiltered(string packageId, int versionsRemoved)
    {
        if (!this.Enabled || versionsRemoved <= 0)
        {
            return;
        }

        DateTimeOffset now = this._currentTimeSource.UtcNow();
        string key = Normalise(packageId);

        lock (this._sync)
        {
            if (this._filters.TryGetValue(key: key, out FilterEntry? entry))
            {
                ++entry.Responses;
                entry.VersionsRemoved += versionsRemoved;
                entry.LastFiltered = now;
            }
            else if (this._filters.Count < MAX_ENTRIES)
            {
                this._filters.Add(key: key, new(responses: 1, versionsRemoved: versionsRemoved, lastFiltered: now));
            }
            else
            {
                return;
            }

            this._dirty = true;
        }
    }

    public StatsResponse GetStats(bool vulnerableOnly, DateTimeOffset? since)
    {
        lock (this._sync)
        {
            List<PackageVersionStats> versions =
            [
                .. this
                    ._versions.Where(item =>
                        (!vulnerableOnly || item.Value.Status.Vulnerable == true)
                        && (since is null || item.Value.LastServed >= since.Value)
                    )
                    .Select(item => ToStats(key: item.Key, entry: item.Value))
                    .OrderBy(item => item.PackageId, StringComparer.Ordinal)
                    .ThenBy(item => item.Version, StringComparer.Ordinal),
            ];

            List<PackageFilterStats> filters =
            [
                .. this
                    ._filters.Where(item => since is null || item.Value.LastFiltered >= since.Value)
                    .Select(item => ToStats(packageId: item.Key, entry: item.Value))
                    .OrderBy(item => item.PackageId, StringComparer.Ordinal),
            ];

            return new(versions: versions, filters: filters);
        }
    }

    public IReadOnlyList<PendingStatusCheck> PendingStatusChecks(DateTimeOffset now, int maxPackages)
    {
        lock (this._sync)
        {
            return
            [
                .. this
                    ._versions.Where(item => NeedsStatusCheck(entry: item.Value, now: now))
                    .GroupBy(
                        keySelector: item => item.Key.PackageId,
                        elementSelector: item => item.Key.Version,
                        comparer: StringComparer.Ordinal
                    )
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Take(maxPackages)
                    .Select(group => new PendingStatusCheck(
                        PackageId: group.Key,
                        [.. group.Order(StringComparer.Ordinal)]
                    )),
            ];
        }
    }

    public void SetStatus(
        PendingStatusCheck check,
        IReadOnlyDictionary<string, PackageVersionStatus> statuses,
        in DateTimeOffset checkedAt
    )
    {
        lock (this._sync)
        {
            foreach (string version in check.Versions)
            {
                if (
                    !this._versions.TryGetValue(
                        key: new(PackageId: check.PackageId, Version: version),
                        out VersionEntry? entry
                    )
                )
                {
                    continue;
                }

                entry.Status = statuses.TryGetValue(key: version, out PackageVersionStatus status)
                    ? status
                    : PackageVersionStatus.Unknown;
                entry.StatusChecked = checkedAt;
                this._dirty = true;
            }
        }
    }

    public async ValueTask FlushAsync(CancellationToken cancellationToken)
    {
        StatsFile? snapshot = this.TakeSnapshotForSave();

        if (snapshot is null)
        {
            return;
        }

        bool written = false;

        try
        {
            written = await this.WriteAsync(snapshot: snapshot, cancellationToken: cancellationToken);
        }
        finally
        {
            // A failed or cancelled write keeps the changes pending so the next flush (including the final one at
            // shutdown) saves them
            if (!written)
            {
                lock (this._sync)
                {
                    this._dirty = true;
                }
            }
        }
    }

    private StatsFile? TakeSnapshotForSave()
    {
        lock (this._sync)
        {
            if (!this._writable || !this._dirty)
            {
                return null;
            }

            this._dirty = false;

            return new(
                schemaVersion: CURRENT_SCHEMA_VERSION,
                [.. this._versions.Select(item => ToStats(key: item.Key, entry: item.Value))],
                [.. this._filters.Select(item => ToStats(packageId: item.Key, entry: item.Value))]
            );
        }
    }

    private async ValueTask<bool> WriteAsync(StatsFile snapshot, CancellationToken cancellationToken)
    {
        string? tempPath = null;

        try
        {
            // The temp file sits beside the stats file so the rename stays on one file system and is atomic
            tempPath = Path.Combine(
                path1: Path.GetDirectoryName(this._fileName) ?? ".",
                path2: Path.GetRandomFileName()
            );

            await using (Stream stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(
                    utf8Json: stream,
                    value: snapshot,
                    jsonTypeInfo: StatsFileJsonContext.Default.StatsFile,
                    cancellationToken: cancellationToken
                );
            }

            File.Move(sourceFileName: tempPath, destFileName: this._fileName, overwrite: true);
            tempPath = null;

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            this._logger.SaveFailed(filename: this._fileName, message: exception.Message, exception: exception);

            return false;
        }
        finally
        {
            if (tempPath is not null)
            {
                this.DeleteTempFile(tempPath);
            }
        }
    }

    private void DeleteTempFile(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            this._logger.TempFileDeletionFailed(filename: tempPath, message: exception.Message, exception: exception);
        }
    }

    public async ValueTask LoadAsync(CancellationToken cancellationToken)
    {
        if (!this.Enabled)
        {
            return;
        }

        lock (this._sync)
        {
            if (this._loaded)
            {
                return;
            }
        }

        bool writable = await this.LoadFileAsync(cancellationToken);

        lock (this._sync)
        {
            this._writable = writable;
            this._loaded = true;
        }
    }

    private async ValueTask<bool> LoadFileAsync(CancellationToken cancellationToken)
    {
        try
        {
            _ = Directory.CreateDirectory(this._folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            this._logger.FolderCreationFailed(folder: this._folder, message: exception.Message, exception: exception);

            return false;
        }

        if (!File.Exists(this._fileName))
        {
            return true;
        }

        StatsFile? file;

        try
        {
            file = JsonSerializer.Deserialize(
                utf8Json: await File.ReadAllBytesAsync(path: this._fileName, cancellationToken: cancellationToken),
                jsonTypeInfo: StatsFileJsonContext.Default.StatsFile
            );
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            // Never overwrite a file that could not be read: it may hold data a later fix can recover
            this._logger.LoadFailed(filename: this._fileName, message: exception.Message, exception: exception);

            return false;
        }

        int schemaVersion = file?.SchemaVersion ?? 0;

        // Schema version 1 is the only version so far; when version 2 is introduced, convert older documents here
        // and mark the store dirty so the next flush rewrites the file in the new format
        if (file is null || schemaVersion != CURRENT_SCHEMA_VERSION)
        {
            this._logger.UnsupportedSchemaVersion(filename: this._fileName, schemaVersion: schemaVersion);

            return false;
        }

        // A hand-edited or damaged file can hold null entries or keys; it is left untouched like an unreadable one
        if (!HasValidEntries(file))
        {
            this._logger.InvalidEntries(this._fileName);

            return false;
        }

        lock (this._sync)
        {
            this.Populate(file);
        }

        return true;
    }

    private static bool HasValidEntries(StatsFile file)
    {
        return (file.Versions ?? []).All(IsValidVersion) && (file.Filters ?? []).All(IsValidFilter);
    }

    private static bool IsValidVersion(PackageVersionStats? item)
    {
        return item is { PackageId: not null, Version: not null };
    }

    private static bool IsValidFilter(PackageFilterStats? item)
    {
        return item is { PackageId: not null };
    }

    private void Populate(StatsFile file)
    {
        foreach (PackageVersionStats item in file.Versions ?? [])
        {
            this._versions[new(PackageId: Normalise(item.PackageId), Version: Normalise(item.Version))] = new(
                downloads: item.Downloads,
                firstServed: item.FirstServed,
                lastServed: item.LastServed
            )
            {
                Status = item.Status,
                StatusChecked = item.StatusChecked,
            };
        }

        foreach (PackageFilterStats item in file.Filters ?? [])
        {
            this._filters[Normalise(item.PackageId)] = new(
                responses: item.Responses,
                versionsRemoved: item.VersionsRemoved,
                lastFiltered: item.LastFiltered
            );
        }
    }

    private static bool NeedsStatusCheck(VersionEntry entry, in DateTimeOffset now)
    {
        if (entry.StatusChecked is not { } statusChecked)
        {
            return true;
        }

        TimeSpan age = now - statusChecked;

        return age >= (entry.Status.IsKnown ? KnownStatusRefresh : UnknownStatusRetry);
    }

    private static string Normalise(string value)
    {
        return value.ToLowerInvariant();
    }

    private static PackageVersionStats ToStats(in VersionKey key, VersionEntry entry)
    {
        return new(
            PackageId: key.PackageId,
            Version: key.Version,
            Downloads: entry.Downloads,
            FirstServed: entry.FirstServed,
            LastServed: entry.LastServed,
            Status: entry.Status,
            StatusChecked: entry.StatusChecked
        );
    }

    private static PackageFilterStats ToStats(string packageId, FilterEntry entry)
    {
        return new(
            PackageId: packageId,
            Responses: entry.Responses,
            VersionsRemoved: entry.VersionsRemoved,
            LastFiltered: entry.LastFiltered
        );
    }

    [DebuggerDisplay("{PackageId} {Version}")]
    private readonly record struct VersionKey(string PackageId, string Version);

    [DebuggerDisplay("Downloads: {Downloads} Last: {LastServed}")]
    private sealed class VersionEntry
    {
        public VersionEntry(long downloads, in DateTimeOffset firstServed, in DateTimeOffset lastServed)
        {
            this.Downloads = downloads;
            this.FirstServed = firstServed;
            this.LastServed = lastServed;
            this.Status = PackageVersionStatus.Unknown;
        }

        public long Downloads { get; set; }

        public DateTimeOffset FirstServed { get; }

        public DateTimeOffset LastServed { get; set; }

        public PackageVersionStatus Status { get; set; }

        public DateTimeOffset? StatusChecked { get; set; }
    }

    [DebuggerDisplay("Responses: {Responses} Removed: {VersionsRemoved}")]
    private sealed class FilterEntry
    {
        public FilterEntry(long responses, long versionsRemoved, in DateTimeOffset lastFiltered)
        {
            this.Responses = responses;
            this.VersionsRemoved = versionsRemoved;
            this.LastFiltered = lastFiltered;
        }

        public long Responses { get; set; }

        public long VersionsRemoved { get; set; }

        public DateTimeOffset LastFiltered { get; set; }
    }
}
