using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Middleware.Extensions;
using Credfeto.Nuget.Proxy.Middleware.LoggingExtensions;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Logging;
using Polly.RateLimiting;
using Polly.Timeout;

namespace Credfeto.Nuget.Proxy.Middleware;

public sealed class NuPkgMiddleware : IMiddleware
{
    private readonly INupkgSource _nupkgSource;
    private readonly ICurrentTimeSource _currentTimeSource;
    private readonly ILogger<NuPkgMiddleware> _logger;
    private readonly IStatsRecorder _statsRecorder;

    public NuPkgMiddleware(
        INupkgSource nupkgSource,
        ICurrentTimeSource currentTimeSource,
        IStatsRecorder statsRecorder,
        ILogger<NuPkgMiddleware> logger
    )
    {
        this._nupkgSource = nupkgSource;
        this._currentTimeSource = currentTimeSource;
        this._statsRecorder = statsRecorder;
        this._logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (context.GetEndpoint() is not null || !IsMatchingRequest(context: context, out string? path))
        {
            await next(context);

            return;
        }

        CancellationToken cancellationToken = context.RequestAborted;
        ProductInfoHeaderValue? userAgent = context.GetUserAgent();

        PackageResult? result = null;

        try
        {
            result = await this._nupkgSource.GetFromUpstreamAsync(
                path: path,
                userAgent: userAgent,
                cancellationToken: cancellationToken
            );

            if (result is null)
            {
                this._logger.NoContent(path);
                await next(context);
                return;
            }

            this._logger.FoundContent(path: path, length: result.ContentLength);
            await this.SuccessAsync(context: context, data: result, cancellationToken: cancellationToken);
            this.RecordServed(path);
        }
        catch (HttpRequestException exception)
        {
            HttpStatusCode errorCode = exception.StatusCode ?? HttpStatusCode.InternalServerError;

            this._logger.HttpError(path: path, statusCode: errorCode, message: exception.Message, exception: exception);
            Failed(context: context, result: errorCode);
        }
        catch (JsonException)
        {
            Failed(context: context, result: HttpStatusCode.InternalServerError);
        }
        catch (Exception exception) when (exception is TimeoutRejectedException or RateLimiterRejectedException)
        {
            this._logger.TooManyRequests(path: path, message: exception.Message, exception: exception);
            TooManyRequests(context);
        }
        catch (Exception exception)
        {
            this._logger.InternalServerError(path: path, message: exception.Message, exception: exception);
            Failed(context: context, result: HttpStatusCode.InternalServerError);
        }
        finally
        {
            if (result is not null)
            {
                await result.DisposeAsync();
            }
        }
    }

    private async ValueTask SuccessAsync(HttpContext context, PackageResult data, CancellationToken cancellationToken)
    {
        context.Response.StatusCode = (int)HttpStatusCode.OK;
        context.Response.Headers.Append(key: "Content-Type", value: "application/octet-stream");
        context.Response.Headers.CacheControl = "public, max-age=63072000, immutable";
        context.Response.Headers.Expires = this
            ._currentTimeSource.UtcNow()
            .AddSeconds(63072000)
            .ToString(format: "ddd, dd MMM yyyy HH:mm:ss 'GMT'", formatProvider: CultureInfo.InvariantCulture);

        if (data.ContentLength is long contentLength)
        {
            context.Response.ContentLength = contentLength;
        }

        if (data.CachedFilePath is string cachedFilePath)
        {
            await context.Response.SendFileAsync(cachedFilePath, cancellationToken);
            return;
        }

        if (data.UpstreamStream is Stream upstreamStream)
        {
            await upstreamStream.CopyToAsync(context.Response.Body, cancellationToken);
        }
    }

    private void RecordServed(string path)
    {
        if (NupkgPath.TryParse(path: path, out string? packageId, out string? version))
        {
            this._statsRecorder.RecordServed(packageId: packageId, version: version);
        }
    }

    private static bool IsMatchingRequest(HttpContext context, [NotNullWhen(true)] out string? path)
    {
        if (
            StringComparer.Ordinal.Equals(x: context.Request.Method, y: "GET")
            && context.Request.Path.HasValue
            && !context.Request.Path.Value.Contains(value: "../", comparisonType: StringComparison.Ordinal)
        )
        {
            path = context.Request.Path.Value;

            return true;
        }

        path = null;

        return false;
    }

    private static void Failed(HttpContext context, HttpStatusCode result)
    {
        context.Response.StatusCode = (int)result;
        context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
    }

    private static void TooManyRequests(HttpContext context)
    {
        context.Response.Clear();
        context.Response.StatusCode = (int)HttpStatusCode.TooManyRequests;
        context.Response.Headers.Append(key: "Retry-After", value: "5");
    }
}
