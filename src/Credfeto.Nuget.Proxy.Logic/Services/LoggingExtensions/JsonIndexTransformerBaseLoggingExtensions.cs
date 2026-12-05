using System;
using System.Net;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using Microsoft.Extensions.Logging;

namespace Credfeto.Nuget.Proxy.Logic.Services.LoggingExtensions;

internal static partial class JsonIndexTransformerBaseLoggingExtensions
{
    [LoggerMessage(
        LogLevel.Information,
        EventId = 2,
        Message = "Retrieved JSON from {upstream} Received Http {statusCode} Length: {length}"
    )]
    public static partial void UpstreamJsonOk(this ILogger logger, Uri upstream, HttpStatusCode statusCode, int length);

    [LoggerMessage(LogLevel.Information, EventId = 3, Message = "Url Replacement: Replaced {from} with {to}")]
    public static partial void LogUriReplace(this ILogger logger, string from, string to);

    [LoggerMessage(LogLevel.Warning, EventId = 4, Message = "Stripping missing replacement urls")]
    public static partial void StrippingMissingReplacementUrls(this ILogger logger);

    [LoggerMessage(LogLevel.Warning, EventId = 5, Message = "Replacement urls: {urls}")]
    public static partial void ReplacementUrls(this ILogger logger, string urls);

    [LoggerMessage(
        LogLevel.Information,
        EventId = 6,
        Message = "Filtered {kind} versions from {upstream}: Length {originalLength} => {filteredLength}"
    )]
    public static partial void FilteredVersionListing(
        this ILogger logger,
        Uri upstream,
        VersionListingKind kind,
        int originalLength,
        int filteredLength
    );

    [LoggerMessage(
        LogLevel.Warning,
        EventId = 7,
        Message = "Could not filter {kind} versions from {upstream}: returning them unfiltered"
    )]
    public static partial void VersionListingNotFiltered(this ILogger logger, Uri upstream, VersionListingKind kind);
}
