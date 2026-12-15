using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.FileSystem.LoggingExtensions;
using Credfeto.Nuget.Proxy.Stats.FileSystem.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.Extensions.Logging;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem;

public sealed class StatsProcessor
{
    // Bounds the upstream registration requests made in one pass so a large backlog is spread over several passes
    public const int MAX_PACKAGES_PER_PASS = 10;

    private static readonly IReadOnlyDictionary<string, PackageVersionStatus> NoStatuses = new Dictionary<
        string,
        PackageVersionStatus
    >(StringComparer.Ordinal);

    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly ILogger<StatsProcessor> _logger;
    private readonly IPackageStatusLookup _packageStatusLookup;
    private readonly StatsStore _store;

    public StatsProcessor(
        StatsStore store,
        IPackageStatusLookup packageStatusLookup,
        ICurrentTimeSource currentTimeSource,
        ILogger<StatsProcessor> logger
    )
    {
        this._store = store;
        this._packageStatusLookup = packageStatusLookup;
        this._currentTimeSource = currentTimeSource;
        this._logger = logger;
    }

    public async ValueTask ProcessAsync(CancellationToken cancellationToken)
    {
        if (!this._store.Enabled)
        {
            return;
        }

        DateTimeOffset now = this._currentTimeSource.UtcNow();

        foreach (
            PendingStatusCheck check in this._store.PendingStatusChecks(now: now, maxPackages: MAX_PACKAGES_PER_PASS)
        )
        {
            IReadOnlyDictionary<string, PackageVersionStatus> statuses = await this.LookupAsync(
                check: check,
                cancellationToken: cancellationToken
            );

            this._store.SetStatus(check: check, statuses: statuses, checkedAt: now);
        }

        await this._store.FlushAsync(cancellationToken);
    }

    private async ValueTask<IReadOnlyDictionary<string, PackageVersionStatus>> LookupAsync(
        PendingStatusCheck check,
        CancellationToken cancellationToken
    )
    {
        try
        {
            return await this._packageStatusLookup.LookupAsync(
                packageId: check.PackageId,
                versions: check.Versions,
                cancellationToken: cancellationToken
            );
        }
        catch (Exception exception)
            when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A failed lookup leaves the status unknown so it is retried later and never reported as safe; a
            // cancellation the caller did not ask for (such as an HttpClient timeout) is a failed lookup too
            this._logger.StatusLookupFailed(
                packageId: check.PackageId,
                message: exception.Message,
                exception: exception
            );

            return NoStatuses;
        }
    }
}
