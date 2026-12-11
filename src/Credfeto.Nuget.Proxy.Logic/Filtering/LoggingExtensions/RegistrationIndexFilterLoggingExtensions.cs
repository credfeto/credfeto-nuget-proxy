using System;
using Microsoft.Extensions.Logging;

namespace Credfeto.Nuget.Proxy.Logic.Filtering.LoggingExtensions;

internal static partial class RegistrationIndexFilterLoggingExtensions
{
    // Logged through the transformer's logger, so the id follows on from JsonIndexTransformerBaseLoggingExtensions
    [LoggerMessage(
        LogLevel.Information,
        EventId = 8,
        Message = "Held back {packageId} {version}: published {age} ago, younger than {minAge}"
    )]
    public static partial void VersionHeldBackByAge(
        this ILogger logger,
        string packageId,
        string version,
        TimeSpan age,
        TimeSpan minAge
    );

    [LoggerMessage(
        LogLevel.Warning,
        EventId = 9,
        Message = "Could not read registration data from {upstream}: unlisted and deprecated versions are not hidden"
    )]
    public static partial void RegistrationDataUnavailable(this ILogger logger, Uri upstream, Exception exception);
}
