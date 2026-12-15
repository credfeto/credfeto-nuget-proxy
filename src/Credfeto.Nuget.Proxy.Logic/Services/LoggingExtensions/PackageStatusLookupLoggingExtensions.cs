using System;
using Microsoft.Extensions.Logging;

namespace Credfeto.Nuget.Proxy.Logic.Services.LoggingExtensions;

internal static partial class PackageStatusLookupLoggingExtensions
{
    [LoggerMessage(
        LogLevel.Warning,
        EventId = 1,
        Message = "Could not read registration data from {upstream}: version status is unknown"
    )]
    public static partial void StatusRegistrationDataUnavailable(
        this ILogger logger,
        Uri upstream,
        Exception exception
    );
}
