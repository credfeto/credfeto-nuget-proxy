using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem;

public static class StatsSetup
{
    public static IServiceCollection AddFileSystemStats(this IServiceCollection services)
    {
        return services
            .AddSingleton<StatsStore>()
            .AddSingleton<IStatsRecorder>(static provider => provider.GetRequiredService<StatsStore>())
            .AddSingleton<IStatsReader>(static provider => provider.GetRequiredService<StatsStore>())
            .AddSingleton<StatsProcessor>()
            .AddHostedService<StatsWorker>();
    }
}
