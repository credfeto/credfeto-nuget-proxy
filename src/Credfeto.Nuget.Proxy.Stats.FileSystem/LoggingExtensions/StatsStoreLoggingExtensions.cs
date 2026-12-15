using System;
using Microsoft.Extensions.Logging;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.LoggingExtensions;

internal static partial class StatsStoreLoggingExtensions
{
    [LoggerMessage(
        LogLevel.Error,
        EventId = 1,
        Message = "Could not read stats file {filename}: {message}; stats will not be saved until it is fixed"
    )]
    public static partial void LoadFailed(
        this ILogger<StatsStore> logger,
        string filename,
        string message,
        Exception exception
    );

    [LoggerMessage(
        LogLevel.Error,
        EventId = 2,
        Message = "Stats file {filename} has unsupported schema version {schemaVersion}; stats will not be saved until it is fixed"
    )]
    public static partial void UnsupportedSchemaVersion(
        this ILogger<StatsStore> logger,
        string filename,
        int schemaVersion
    );

    [LoggerMessage(LogLevel.Error, EventId = 3, Message = "Failed to save stats file {filename}: {message}")]
    public static partial void SaveFailed(
        this ILogger<StatsStore> logger,
        string filename,
        string message,
        Exception exception
    );

    [LoggerMessage(LogLevel.Warning, EventId = 4, Message = "Failed to delete temp file {filename}: {message}")]
    public static partial void TempFileDeletionFailed(
        this ILogger<StatsStore> logger,
        string filename,
        string message,
        Exception exception
    );

    [LoggerMessage(
        LogLevel.Error,
        EventId = 5,
        Message = "Could not create stats folder {folder}: {message}; stats will not be saved"
    )]
    public static partial void FolderCreationFailed(
        this ILogger<StatsStore> logger,
        string folder,
        string message,
        Exception exception
    );

    [LoggerMessage(
        LogLevel.Error,
        EventId = 6,
        Message = "Stats file {filename} has missing or incomplete entries; stats will not be saved until it is fixed"
    )]
    public static partial void InvalidEntries(this ILogger<StatsStore> logger, string filename);
}
