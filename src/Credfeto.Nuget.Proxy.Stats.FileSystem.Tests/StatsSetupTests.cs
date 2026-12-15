using System.IO;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.Tests;

public sealed class StatsSetupTests : DependencyInjectionTestsBase
{
    public StatsSetupTests(ITestOutputHelper output)
        : base(output: output, dependencyInjectionRegistration: Configure) { }

    private static IServiceCollection Configure(IServiceCollection services)
    {
        return services
            .AddFileSystemStats()
            .AddMockedService<ICurrentTimeSource>()
            .AddMockedService<IPackageStatusLookup>()
            .AddMockedService<IOptions<ProxyServerConfig>>(static o =>
                o.Value.Returns(
                    new ProxyServerConfig
                    {
                        Stats = new() { Enabled = false, Path = Path.GetTempPath() },
                    }
                )
            );
    }

    [Fact]
    public void IStatsRecorderShouldBeRegistered()
    {
        this.RequireService<IStatsRecorder>();
    }

    [Fact]
    public void IStatsReaderShouldBeRegistered()
    {
        this.RequireService<IStatsReader>();
    }

    [Fact]
    public void StatsProcessorShouldBeRegistered()
    {
        this.RequireService<StatsProcessor>();
    }

    [Fact]
    public void RecorderAndReaderShareOneStore()
    {
        StatsStore store = this.ServiceProvider.GetRequiredService<StatsStore>();

        Assert.Same(expected: store, actual: this.ServiceProvider.GetRequiredService<IStatsRecorder>());
        Assert.Same(expected: store, actual: this.ServiceProvider.GetRequiredService<IStatsReader>());
    }

    [Fact]
    public void StatsWorkerShouldBeRegistered()
    {
        Assert.Contains(this.ServiceProvider.GetServices<IHostedService>(), static service => service is StatsWorker);
    }
}
