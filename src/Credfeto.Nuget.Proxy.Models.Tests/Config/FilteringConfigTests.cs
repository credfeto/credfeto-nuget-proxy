using System;
using Credfeto.Nuget.Proxy.Models.Config;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Models.Tests.Config;

public sealed class FilteringConfigTests : LoggingTestBase
{
    public FilteringConfigTests(ITestOutputHelper output)
        : base(output) { }

    [Fact]
    public void DefaultConstructorSetsExpectedValues()
    {
        FilteringConfig config = new();

        Assert.True(config.IncludePreRelease, userMessage: "Expected pre-release versions to be included by default");
        Assert.Equal(expected: 0, actual: config.MaxVersions);
        Assert.Equal(expected: TimeSpan.Zero, actual: config.MinAge);
        Assert.Empty(config.MinAgeExempt);
        Assert.False(config.IsEnabled, userMessage: "Expected filtering to be disabled by default");
    }

    [Fact]
    public void IsEnabled_IgnoresMinAgeExempt()
    {
        FilteringConfig config = new() { MinAgeExempt = ["Credfeto.*"] };

        Assert.False(config.IsEnabled, userMessage: "Expected exemptions alone not to enable filtering");
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    public static void IsEnabled_DependsOnMinAge(long minAgeTicks, bool expected)
    {
        FilteringConfig config = new() { MinAge = TimeSpan.FromTicks(minAgeTicks) };

        Assert.Equal(expected: expected, actual: config.IsEnabled);
    }

    [Theory]
    [InlineData(true, 0, false)]
    [InlineData(false, 0, true)]
    [InlineData(true, 1, true)]
    [InlineData(true, -1, false)]
    [InlineData(false, 5, true)]
    public static void IsEnabled_DependsOnSettings(bool includePreRelease, int maxVersions, bool expected)
    {
        FilteringConfig config = new() { IncludePreRelease = includePreRelease, MaxVersions = maxVersions };

        Assert.Equal(expected: expected, actual: config.IsEnabled);
    }
}
