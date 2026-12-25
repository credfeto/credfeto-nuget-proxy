using System;
using System.Collections.Generic;
using System.IO;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Server.Helpers;
using Credfeto.Nuget.Proxy.Server.Helpers.Exceptions;
using FunFair.Test.Common;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Credfeto.Nuget.Proxy.Server.Tests.Helpers;

public sealed class ProxyServerConfigBinderTests : TestBase
{
    private const string SECTION = "Proxy";

    [Fact]
    public static void EverySettingIsBound()
    {
        ProxyServerConfig config = Bind(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Proxy:UpstreamUrls:0"] = "https://first.example.com",
                ["Proxy:UpstreamUrls:1"] = "https://second.example.com",
                ["Proxy:PublicUrl"] = "https://proxy.example.com/",
                ["Proxy:Metadata"] = "/srv/metadata",
                ["Proxy:Packages"] = "/srv/packages",
                ["Proxy:JsonMaxAgeSeconds"] = "123",
                ["Proxy:Filtering:IncludePreRelease"] = "false",
                ["Proxy:Filtering:MaxVersions"] = "7",
                ["Proxy:Filtering:MinAge"] = "1.02:03:04",
                ["Proxy:Filtering:MinAgeExempt:0"] = "Credfeto.*",
                ["Proxy:Filtering:MinAgeExempt:1"] = "Newtonsoft.Json",
                ["Proxy:Filtering:HideVulnerable"] = "true",
                ["Proxy:Filtering:MinVulnerabilitySeverity"] = "High",
                ["Proxy:Stats:Enabled"] = "false",
                ["Proxy:Stats:Path"] = "/srv/stats",
            }
        );

        Assert.Equal(
            expected: ["https://first.example.com", "https://second.example.com"],
            actual: config.UpstreamUrls
        );
        Assert.Equal(expected: new Uri("https://proxy.example.com/"), actual: config.PublicUrl);
        Assert.Equal(expected: "/srv/metadata", actual: config.Metadata);
        Assert.Equal(expected: "/srv/packages", actual: config.Packages);
        Assert.Equal(expected: 123, actual: config.JsonMaxAgeSeconds);
        Assert.False(config.Filtering.IncludePreRelease, userMessage: "IncludePreRelease should be bound");
        Assert.Equal(expected: 7, actual: config.Filtering.MaxVersions);
        Assert.Equal(
            expected: new TimeSpan(days: 1, hours: 2, minutes: 3, seconds: 4),
            actual: config.Filtering.MinAge
        );
        Assert.Equal(expected: ["Credfeto.*", "Newtonsoft.Json"], actual: config.Filtering.MinAgeExempt);
        Assert.True(config.Filtering.HideVulnerable, userMessage: "HideVulnerable should be bound");
        Assert.Equal(expected: VulnerabilitySeverity.High, actual: config.Filtering.MinVulnerabilitySeverity);
        Assert.False(config.Stats.Enabled, userMessage: "Stats:Enabled should be bound");
        Assert.Equal(expected: "/srv/stats", actual: config.Stats.Path);
    }

    [Fact]
    public static void AbsentSettingsKeepTheCurrentValues()
    {
        ProxyServerConfig config = new()
        {
            UpstreamUrls = ["https://upstream.example.com"],
            PublicUrl = new("https://current.example.com"),
            Metadata = "/current/metadata",
            Packages = "/current/packages",
            JsonMaxAgeSeconds = 5,
            Filtering = new()
            {
                IncludePreRelease = false,
                MaxVersions = 3,
                MinAge = TimeSpan.FromHours(2),
                MinAgeExempt = ["Current.*"],
                HideVulnerable = true,
                MinVulnerabilitySeverity = VulnerabilitySeverity.Critical,
            },
            Stats = new() { Enabled = false, Path = "/current/stats" },
        };

        ProxyServerConfigBinder.Bind(
            section: Section(new Dictionary<string, string?>(StringComparer.Ordinal)),
            options: config
        );

        Assert.Equal(expected: ["https://upstream.example.com"], actual: config.UpstreamUrls);
        Assert.Equal(expected: new Uri("https://current.example.com"), actual: config.PublicUrl);
        Assert.Equal(expected: "/current/metadata", actual: config.Metadata);
        Assert.Equal(expected: "/current/packages", actual: config.Packages);
        Assert.Equal(expected: 5, actual: config.JsonMaxAgeSeconds);
        Assert.False(config.Filtering.IncludePreRelease, userMessage: "IncludePreRelease should be kept");
        Assert.Equal(expected: 3, actual: config.Filtering.MaxVersions);
        Assert.Equal(expected: TimeSpan.FromHours(2), actual: config.Filtering.MinAge);
        Assert.Equal(expected: ["Current.*"], actual: config.Filtering.MinAgeExempt);
        Assert.True(config.Filtering.HideVulnerable, userMessage: "HideVulnerable should be kept");
        Assert.Equal(expected: VulnerabilitySeverity.Critical, actual: config.Filtering.MinVulnerabilitySeverity);
        Assert.False(config.Stats.Enabled, userMessage: "Stats:Enabled should be kept");
        Assert.Equal(expected: "/current/stats", actual: config.Stats.Path);
    }

    [Fact]
    public static void EmptySectionLeavesTheDefaults()
    {
        ProxyServerConfig config = Bind(new Dictionary<string, string?>(StringComparer.Ordinal));

        Assert.Empty(config.UpstreamUrls);
        Assert.True(
            ProxyServerConfigValidation.IsPlaceholderPublicUrl(config),
            userMessage: "PublicUrl should be the placeholder"
        );
        Assert.Equal(expected: "/data/.json", actual: config.Metadata);
        Assert.Equal(expected: "/data/packages", actual: config.Packages);
        Assert.Equal(expected: 60, actual: config.JsonMaxAgeSeconds);
        Assert.True(config.Filtering.IncludePreRelease, userMessage: "IncludePreRelease should default to true");
        Assert.Equal(expected: 0, actual: config.Filtering.MaxVersions);
        Assert.Equal(expected: TimeSpan.Zero, actual: config.Filtering.MinAge);
        Assert.Empty(config.Filtering.MinAgeExempt);
        Assert.False(config.Filtering.HideVulnerable, userMessage: "HideVulnerable should default to false");
        Assert.Equal(expected: VulnerabilitySeverity.Low, actual: config.Filtering.MinVulnerabilitySeverity);
        Assert.True(config.Stats.Enabled, userMessage: "Stats:Enabled should default to true");
        Assert.Equal(expected: "/data/stats", actual: config.Stats.Path);
    }

    [Fact]
    public static void ShippedSettingsAreBound()
    {
        string path = Path.Combine(path1: AppContext.BaseDirectory, path2: "appsettings.json");

        Assert.True(File.Exists(path), userMessage: "The shipped appsettings.json is copied next to the tests");

        IConfigurationRoot settings = new ConfigurationBuilder()
            .AddJsonFile(path: path, optional: false, reloadOnChange: false)
            .Build();

        ProxyServerConfig config = new();
        ProxyServerConfigBinder.Bind(section: settings.GetSection(SECTION), options: config);

        Assert.Equal(expected: ["https://api.nuget.org"], actual: config.UpstreamUrls);
        Assert.Equal(expected: new Uri("http://localhost:8080"), actual: config.PublicUrl);
        Assert.Equal(expected: "/cache/nuget-proxy/json", actual: config.Metadata);
        Assert.Equal(expected: "/cache/nuget-proxy/packages", actual: config.Packages);
        Assert.Empty(config.Filtering.MinAgeExempt);
        Assert.Equal(expected: "/data/stats", actual: config.Stats.Path);
    }

    [Theory]
    [InlineData("low", VulnerabilitySeverity.Low)]
    [InlineData("MODERATE", VulnerabilitySeverity.Moderate)]
    [InlineData("Critical", VulnerabilitySeverity.Critical)]
    [InlineData("2", VulnerabilitySeverity.High)]
    public static void SeverityIsParsedIgnoringCase(string value, VulnerabilitySeverity expected)
    {
        ProxyServerConfig config = Bind(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Proxy:Filtering:MinVulnerabilitySeverity"] = value,
            }
        );

        Assert.Equal(expected: expected, actual: config.Filtering.MinVulnerabilitySeverity);
    }

    [Fact]
    public static void UndefinedNumericSeverityIsLeftForValidation()
    {
        ProxyServerConfig config = Bind(
            new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["Proxy:Filtering:MinVulnerabilitySeverity"] = "7",
            }
        );

        Assert.False(
            ProxyServerConfigValidation.MinVulnerabilitySeverityIsDefined(config),
            userMessage: "An undefined severity should fail validation"
        );
    }

    [Fact]
    public static void RelativePublicUrlIsLeftForValidation()
    {
        ProxyServerConfig config = Bind(
            new Dictionary<string, string?>(StringComparer.Ordinal) { ["Proxy:PublicUrl"] = "relative/path" }
        );

        Assert.False(config.PublicUrl.IsAbsoluteUri, userMessage: "PublicUrl should be bound as given");
        Assert.False(
            ProxyServerConfigValidation.PublicUrlIsAbsolute(config),
            userMessage: "A relative PublicUrl should fail validation"
        );
    }

    [Theory]
    [InlineData("Proxy:PublicUrl", "http://localhost:99999")]
    [InlineData("Proxy:JsonMaxAgeSeconds", "")]
    [InlineData("Proxy:JsonMaxAgeSeconds", "sixty")]
    [InlineData("Proxy:JsonMaxAgeSeconds", "1.5")]
    [InlineData("Proxy:Filtering:IncludePreRelease", "yes")]
    [InlineData("Proxy:Filtering:MaxVersions", "many")]
    [InlineData("Proxy:Filtering:MinAge", "soon")]
    [InlineData("Proxy:Filtering:HideVulnerable", "1")]
    [InlineData("Proxy:Filtering:MinVulnerabilitySeverity", "Severe")]
    [InlineData("Proxy:Stats:Enabled", "on")]
    public static void InvalidValueIsRejected(string key, string value)
    {
        InvalidProxyConfigException exception = Assert.Throws<InvalidProxyConfigException>(() =>
            Bind(new Dictionary<string, string?>(StringComparer.Ordinal) { [key] = value })
        );

        Assert.Equal(expected: $"Invalid value for {key}: \"{value}\"", actual: exception.Message);
    }

    private static ProxyServerConfig Bind(IReadOnlyDictionary<string, string?> values)
    {
        ProxyServerConfig config = new();
        ProxyServerConfigBinder.Bind(section: Section(values), options: config);

        return config;
    }

    private static IConfigurationSection Section(IReadOnlyDictionary<string, string?> values)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build().GetSection(SECTION);
    }
}
