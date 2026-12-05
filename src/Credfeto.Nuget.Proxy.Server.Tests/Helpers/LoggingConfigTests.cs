using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Server.Helpers;
using Credfeto.Nuget.Proxy.Server.Helpers.Exceptions;
using FunFair.Test.Common;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Xunit;

namespace Credfeto.Nuget.Proxy.Server.Tests.Helpers;

public sealed class LoggingConfigTests : TestBase
{
    private const string FRAMEWORK_SOURCE = "Microsoft.AspNetCore.Routing.EndpointMiddleware";
    private const string APP_SOURCE = "Credfeto.Nuget.Proxy.Middleware.JsonMiddleware";

    [Fact]
    public async Task ShippedSettingsDropFrameworkInformationAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteAsync(
            ShippedSettings(),
            source: FRAMEWORK_SOURCE,
            level: LogEventLevel.Information
        );

        Assert.Empty(written);
    }

    [Fact]
    public async Task ShippedSettingsKeepFrameworkWarningsAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteAsync(
            ShippedSettings(),
            source: FRAMEWORK_SOURCE,
            level: LogEventLevel.Warning
        );

        Assert.Single(written);
    }

    [Fact]
    public async Task ShippedSettingsKeepAppInformationAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteAsync(
            ShippedSettings(),
            source: APP_SOURCE,
            level: LogEventLevel.Information
        );

        Assert.Single(written);
    }

    [Fact]
    public async Task ShippedSettingsDropAppDebugAsync()
    {
        IReadOnlyList<LogEvent> written = await WriteAsync(
            ShippedSettings(),
            source: APP_SOURCE,
            level: LogEventLevel.Debug
        );

        Assert.Empty(written);
    }

    [Fact]
    public async Task CategoryOverrideBringsFrameworkInformationBackAsync()
    {
        IConfiguration settings = ShippedSettings(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "Information",
            }
        );

        IReadOnlyList<LogEvent> written = await WriteAsync(
            settings,
            source: FRAMEWORK_SOURCE,
            level: LogEventLevel.Information
        );

        Assert.Single(written);
    }

    [Fact]
    public async Task DefaultOverrideBringsAppDebugBackAsync()
    {
        IConfiguration settings = ShippedSettings(
            new Dictionary<string, string?>(StringComparer.Ordinal) { ["Logging:LogLevel:Default"] = "Debug" }
        );

        IReadOnlyList<LogEvent> written = await WriteAsync(settings, source: APP_SOURCE, level: LogEventLevel.Debug);

        Assert.Single(written);
    }

    [Fact]
    public async Task NoLogLevelSectionMeansInformationAsync()
    {
        IConfiguration settings = new ConfigurationBuilder().Build();

        Assert.Single(await WriteAsync(settings, source: APP_SOURCE, level: LogEventLevel.Information));
        Assert.Empty(await WriteAsync(settings, source: APP_SOURCE, level: LogEventLevel.Debug));
    }

    [Theory]
    [InlineData("Trace", LogEventLevel.Verbose)]
    [InlineData("debug", LogEventLevel.Debug)]
    [InlineData("Information", LogEventLevel.Information)]
    [InlineData("WARNING", LogEventLevel.Warning)]
    [InlineData("Error", LogEventLevel.Error)]
    [InlineData("Critical", LogEventLevel.Fatal)]
    public static void ParseLevelMapsMicrosoftLevels(string value, LogEventLevel expected)
    {
        Assert.Equal(expected: expected, actual: LoggingConfig.ParseLevel(category: "Default", value: value));
    }

    [Fact]
    public async Task NoneSwitchesASourceOffAsync()
    {
        IConfiguration settings = ShippedSettings(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "None",
            }
        );

        Assert.Empty(await WriteAsync(settings, source: FRAMEWORK_SOURCE, level: LogEventLevel.Fatal));
    }

    [Theory]
    [InlineData("")]
    [InlineData("3")]
    [InlineData("Loud")]
    public static void InvalidLevelIsRejected(string value)
    {
        Assert.Throws<InvalidLogLevelException>(() => LoggingConfig.ParseLevel(category: "Default", value: value));
    }

    private static IConfiguration ShippedSettings(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        string path = Path.Combine(path1: AppContext.BaseDirectory, path2: "appsettings.json");

        Assert.True(File.Exists(path), userMessage: "The shipped appsettings.json is copied next to the tests");

        return new ConfigurationBuilder()
            .AddJsonFile(path: path, optional: false, reloadOnChange: false)
            .AddInMemoryCollection(overrides ?? new Dictionary<string, string?>(StringComparer.Ordinal))
            .Build();
    }

    private static async Task<IReadOnlyList<LogEvent>> WriteAsync(
        IConfiguration settings,
        string source,
        LogEventLevel level
    )
    {
        CollectingSink sink = new();

        await using (
            Logger logger = new LoggerConfiguration().ApplyLogLevels(settings).WriteTo.Sink(sink).CreateLogger()
        )
        {
            logger
                .ForContext(propertyName: Constants.SourceContextPropertyName, value: source)
                .Write(level: level, messageTemplate: "Test message");
        }

        return sink.Events;
    }

    private sealed class CollectingSink : ILogEventSink
    {
        private readonly List<LogEvent> _events = [];

        public IReadOnlyList<LogEvent> Events => this._events;

        public void Emit(LogEvent logEvent)
        {
            this._events.Add(logEvent);
        }
    }
}
