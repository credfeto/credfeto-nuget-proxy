using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem;

public sealed class StatsWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private readonly StatsProcessor _processor;
    private readonly StatsStore _store;

    public StatsWorker(StatsStore store, StatsProcessor processor)
    {
        this._store = store;
        this._processor = processor;
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // The host waits for StartAsync, so the saved stats are loaded before requests are recorded on top of them
        await this._store.LoadAsync(cancellationToken);

        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!this._store.Enabled)
        {
            return;
        }

        try
        {
            using PeriodicTimer timer = new(Interval);

            // Disposing the timer on shutdown ends the wait with false rather than a cancellation exception
            await using (stoppingToken.Register(timer.Dispose))
            {
                while (await timer.WaitForNextTickAsync(CancellationToken.None))
                {
                    await this._processor.ProcessAsync(stoppingToken);
                }
            }
        }
        finally
        {
            // Shutting down cancels the timer wait: save anything recorded since the last pass
            await this._store.FlushAsync(CancellationToken.None);
        }
    }
}
