using System;
using System.Globalization;
using System.Net;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;

namespace Credfeto.Nuget.Proxy.Middleware;

public static class StatsEndpoint
{
    public const string PATH = "/stats";

    public const int MAX_DAYS = 36500;

    private const string VULNERABLE_PARAMETER = "vulnerable";

    private const string DAYS_PARAMETER = "days";

    public static IEndpointRouteBuilder MapStats(this IEndpointRouteBuilder endpoints, StatsConfig config)
    {
        if (config.Enabled)
        {
            endpoints.MapGet(pattern: PATH, requestDelegate: GetStatsAsync);
        }

        return endpoints;
    }

    private static Task GetStatsAsync(HttpContext context)
    {
        IQueryCollection query = context.Request.Query;

        if (!TryGetVulnerableOnly(query: query, out bool vulnerableOnly) || !TryGetDays(query: query, out int? days))
        {
            context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
            context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";

            return Task.CompletedTask;
        }

        IServiceProvider services = context.RequestServices;
        DateTimeOffset? since = days is int window
            ? services.GetRequiredService<ICurrentTimeSource>().UtcNow().AddDays(-window)
            : null;

        StatsResponse stats = services
            .GetRequiredService<IStatsReader>()
            .GetStats(vulnerableOnly: vulnerableOnly, since: since);

        context.Response.StatusCode = (int)HttpStatusCode.OK;
        context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";

        return context.Response.WriteAsJsonAsync(
            value: stats,
            jsonTypeInfo: AppJsonContexts.Default.StatsResponse,
            cancellationToken: context.RequestAborted
        );
    }

    private static bool TryGetVulnerableOnly(IQueryCollection query, out bool vulnerableOnly)
    {
        if (!query.TryGetValue(key: VULNERABLE_PARAMETER, out StringValues values))
        {
            vulnerableOnly = false;

            return true;
        }

        if (values.Count == 1 && bool.TryParse(value: values[0], out vulnerableOnly))
        {
            return true;
        }

        vulnerableOnly = false;

        return false;
    }

    private static bool TryGetDays(IQueryCollection query, out int? days)
    {
        days = null;

        if (!query.TryGetValue(key: DAYS_PARAMETER, out StringValues values))
        {
            return true;
        }

        if (
            values.Count == 1
            && int.TryParse(
                s: values[0],
                style: NumberStyles.None,
                provider: CultureInfo.InvariantCulture,
                out int parsed
            )
            && parsed is >= 1 and <= MAX_DAYS
        )
        {
            days = parsed;

            return true;
        }

        return false;
    }
}
