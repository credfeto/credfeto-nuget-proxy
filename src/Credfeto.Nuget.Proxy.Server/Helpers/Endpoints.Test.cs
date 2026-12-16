using System;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Models.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Credfeto.Nuget.Proxy.Server.Helpers;

internal static partial class Endpoints
{
    private static WebApplication ConfigureTestEndpoints(this WebApplication app)
    {
        Console.WriteLine("Configuring Test/Ping Endpoint");

        app.MapGet(pattern: "/ping", requestDelegate: static context => PingAsync(context));

        return app;
    }

    private static Task PingAsync(HttpContext context)
    {
        return context.Response.WriteAsJsonAsync(
            value: PingPong.Model,
            jsonTypeInfo: AppJsonContexts.Default.PongDto,
            cancellationToken: context.RequestAborted
        );
    }
}
