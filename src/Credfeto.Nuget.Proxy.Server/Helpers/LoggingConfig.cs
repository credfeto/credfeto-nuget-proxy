using System;
using System.Linq;
using Credfeto.Nuget.Proxy.Server.Helpers.Exceptions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;

namespace Credfeto.Nuget.Proxy.Server.Helpers;

public static class LoggingConfig
{
    public const string LOG_LEVEL_SECTION = "Logging:LogLevel";

    public const LogEventLevel DEFAULT_LEVEL = LogEventLevel.Information;

    private const string DEFAULT_CATEGORY = "Default";

    // One above Fatal is what Serilog treats as off, which Microsoft.Extensions.Logging calls None.
    private const LogEventLevel OFF = LogEventLevel.Fatal + 1;

    // Serilog decides what is written, so the Logging:LogLevel section (from appsettings.json and the
    // environment, e.g. Logging__LogLevel__Microsoft.AspNetCore) becomes the Serilog minimum level and
    // per-source overrides. Read by hand, not with ReadFrom.Configuration, so it stays trim and AOT safe.
    public static LoggerConfiguration ApplyLogLevels(this LoggerConfiguration configuration, IConfiguration settings)
    {
        LoggerConfiguration result = configuration.MinimumLevel.Is(DEFAULT_LEVEL);

        foreach (IConfigurationSection category in settings.GetSection(LOG_LEVEL_SECTION).GetChildren())
        {
            LogEventLevel level = ParseLevel(category: category.Key, value: category.Value);

            result = StringComparer.OrdinalIgnoreCase.Equals(x: category.Key, y: DEFAULT_CATEGORY)
                ? result.MinimumLevel.Is(level)
                : result.MinimumLevel.Override(source: category.Key, minimumLevel: level);
        }

        return result;
    }

    public static LogEventLevel ParseLevel(string category, string? value)
    {
        // Letters only, so a numeric value (which Enum.TryParse would accept) is rejected rather than guessed at.
        if (
            string.IsNullOrWhiteSpace(value)
            || !value.All(char.IsAsciiLetter)
            || !Enum.TryParse(value: value, ignoreCase: true, out LogLevel level)
        )
        {
            throw new InvalidLogLevelException($"Invalid log level for {LOG_LEVEL_SECTION}:{category}: \"{value}\"");
        }

        return level switch
        {
            LogLevel.Trace => LogEventLevel.Verbose,
            LogLevel.Debug => LogEventLevel.Debug,
            LogLevel.Information => LogEventLevel.Information,
            LogLevel.Warning => LogEventLevel.Warning,
            LogLevel.Error => LogEventLevel.Error,
            LogLevel.Critical => LogEventLevel.Fatal,
            _ => OFF,
        };
    }
}
