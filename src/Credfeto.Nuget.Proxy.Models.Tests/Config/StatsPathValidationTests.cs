using Credfeto.Nuget.Proxy.Models.Config;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Models.Tests.Config;

public sealed class StatsPathValidationTests : LoggingTestBase
{
    private const string METADATA = "/cache/metadata";
    private const string PACKAGES = "/cache/packages";

    public StatsPathValidationTests(ITestOutputHelper output)
        : base(output) { }

    private static ProxyServerConfig Create(bool enabled, string statsPath)
    {
        return new()
        {
            Metadata = METADATA,
            Packages = PACKAGES,
            Stats = new() { Enabled = enabled, Path = statsPath },
        };
    }

    [Fact]
    public void Defaults_AreEnabledWithAPath()
    {
        StatsConfig config = new();

        Assert.True(condition: config.Enabled, userMessage: "Stats should be enabled by default");
        Assert.Equal(expected: "/data/stats", actual: config.Path);
    }

    [Theory]
    [InlineData("/data/stats")]
    [InlineData("/cache/stats")]
    [InlineData("/cache/metadata-stats")]
    [InlineData("/cache/packages2")]
    public static void StatsPathIsValid_IsTrue_WhenSeparateFromTheCaches(string statsPath)
    {
        Assert.True(
            condition: ProxyServerConfigValidation.StatsPathIsValid(Create(enabled: true, statsPath: statsPath)),
            userMessage: "A stats folder apart from both caches should be accepted"
        );
    }

    [Theory]
    [InlineData("/cache/metadata")]
    [InlineData("/cache/metadata/")]
    [InlineData("/cache/metadata/stats")]
    [InlineData("/cache/packages")]
    [InlineData("/cache/packages/stats")]
    [InlineData("/cache")]
    [InlineData("/")]
    [InlineData("/cache/../cache/packages/stats")]
    public static void StatsPathIsValid_IsFalse_WhenInsideOrContainingACache(string statsPath)
    {
        Assert.False(
            condition: ProxyServerConfigValidation.StatsPathIsValid(Create(enabled: true, statsPath: statsPath)),
            userMessage: "Clearing a cache must never remove the stats"
        );
    }

    [Theory]
    [InlineData("/cache/packages/", "/cache/packages/stats")]
    [InlineData("/cache/packages//", "/cache/packages")]
    [InlineData("/cache/packages/", "/cache")]
    public static void StatsPathIsValid_IsFalse_WhenTheCachePathEndsWithASeparator(
        string packagesPath,
        string statsPath
    )
    {
        ProxyServerConfig config = new()
        {
            Metadata = METADATA,
            Packages = packagesPath,
            Stats = new() { Enabled = true, Path = statsPath },
        };

        Assert.False(
            condition: ProxyServerConfigValidation.StatsPathIsValid(config),
            userMessage: "A trailing separator on the cache path must not hide an overlap"
        );
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\0path")]
    public static void StatsPathIsValid_IsFalse_WhenPathCannotBeResolved(string statsPath)
    {
        Assert.False(
            condition: ProxyServerConfigValidation.StatsPathIsValid(Create(enabled: true, statsPath: statsPath)),
            userMessage: "An unusable stats path should be rejected"
        );
    }

    [Fact]
    public void StatsPathIsValid_IsTrue_WhenDisabledWhateverThePath()
    {
        Assert.True(
            condition: ProxyServerConfigValidation.StatsPathIsValid(Create(enabled: false, statsPath: METADATA)),
            userMessage: "A disabled stats store needs no path"
        );
    }

    [Fact]
    public void StatsPathIsValid_IsTrue_WhenCachePathsAreNotSet()
    {
        ProxyServerConfig config = new()
        {
            Metadata = "",
            Packages = "",
            Stats = new() { Enabled = true, Path = "/data/stats" },
        };

        Assert.True(
            condition: ProxyServerConfigValidation.StatsPathIsValid(config),
            userMessage: "Unset cache paths cannot overlap the stats folder"
        );
    }
}
