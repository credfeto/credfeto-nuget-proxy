using System.Net.Http;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Package.Storage.Interfaces;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests;

public sealed class LogicSetupTests : DependencyInjectionTestsBase
{
    public LogicSetupTests(ITestOutputHelper output)
        : base(output: output, dependencyInjectionRegistration: Configure) { }

    private static IServiceCollection Configure(IServiceCollection services)
    {
        return services
            .AddLogic()
            .AddMockedService<IOptions<ProxyServerConfig>>(static o =>
                o.Value.Returns(new ProxyServerConfig { UpstreamUrls = ["https://api.nuget.org"] })
            )
            .AddMockedService<ICurrentTimeSource>()
            .AddMockedService<IJsonStorage>()
            .AddMockedService<IPackageStorage>()
            .AddMockedService<IStatsRecorder>();
    }

    [Fact]
    public void IJsonTransformersShouldBeRegistered()
    {
        IJsonTransformer[] transformers = [.. this.ServiceProvider.GetServices<IJsonTransformer>()];

        Assert.Contains(transformers, static transformer => transformer.IsNuget);
        Assert.Contains(transformers, static transformer => !transformer.IsNuget);
    }

    [Fact]
    public void IJsonDownloaderShouldBeRegistered()
    {
        this.RequireService<IJsonDownloader>();
    }

    [Fact]
    public void IPackageDownloaderShouldBeRegistered()
    {
        this.RequireService<IPackageDownloader>();
    }

    [Fact]
    public void INupkgSourceShouldBeRegistered()
    {
        this.RequireService<INupkgSource>();
    }

    [Fact]
    public void IPackageStatusLookupShouldBeRegistered()
    {
        this.RequireService<IPackageStatusLookup>();
    }

    [Fact]
    public void CanCreateJsonHttpClient()
    {
        IHttpClientFactory factory = this.GetService<IHttpClientFactory>();

        using HttpClient client = factory.CreateClient(HttpClientNames.Json);

        Assert.NotNull(client);
    }

    [Fact]
    public void CanCreateNugetPackageHttpClient()
    {
        IHttpClientFactory factory = this.GetService<IHttpClientFactory>();

        using HttpClient client = factory.CreateClient(HttpClientNames.NugetPackage);

        Assert.NotNull(client);
    }
}
