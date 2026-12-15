using System;
using Microsoft.Extensions.Logging;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.LoggingExtensions;

internal static partial class StatsProcessorLoggingExtensions
{
    [LoggerMessage(LogLevel.Warning, EventId = 1, Message = "Could not look up status of {packageId}: {message}")]
    public static partial void StatusLookupFailed(
        this ILogger<StatsProcessor> logger,
        string packageId,
        string message,
        Exception exception
    );
}
