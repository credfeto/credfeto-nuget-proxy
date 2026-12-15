using System;
using Credfeto.Nuget.Proxy.Middleware;
using Credfeto.Nuget.Proxy.Models.Config;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Credfeto.Nuget.Proxy.Server.Helpers;

internal static partial class Endpoints
{
    private static WebApplication ConfigureStatsEndpoints(this WebApplication app)
    {
        StatsConfig config = app.Services.GetRequiredService<IOptions<ProxyServerConfig>>().Value.Stats;

        Console.WriteLine(config.Enabled ? "Configuring Stats Endpoint" : "Stats Endpoint disabled");

        app.MapStats(config);

        return app;
    }
}
