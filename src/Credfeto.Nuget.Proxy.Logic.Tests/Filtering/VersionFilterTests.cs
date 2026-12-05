using System;
using System.Collections.Generic;
using System.Linq;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using Credfeto.Nuget.Proxy.Models.Config;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Filtering;

public sealed class VersionFilterTests : LoggingTestBase
{
    // Sorted: upstream order (ascending versions)
    private static readonly string[] Versions = ["1.0.0", "1.1.0-beta", "1.1.0", "1.2.0", "1.3.0-beta"];

    public VersionFilterTests(ITestOutputHelper output)
        : base(output) { }

    [Fact]
    public void SelectAllowed_DropsPreReleases_WhenPreReleasesAreExcluded()
    {
        VersionFilter filter = new(new() { IncludePreRelease = false });

        // Sort order: version, ascending
        AssertAllowed(filter: filter, expected: ["1.0.0", "1.1.0", "1.2.0"]);
    }

    [Fact]
    public void SelectAllowed_KeepsHighestVersions_WhenMaxVersionsIsSet()
    {
        VersionFilter filter = new(new() { MaxVersions = 2 });

        // Sort order: version, ascending
        AssertAllowed(filter: filter, expected: ["1.2.0", "1.3.0-beta"]);
    }

    [Fact]
    public void SelectAllowed_KeepsHighestStableVersions_WhenBothSettingsApply()
    {
        VersionFilter filter = new(new() { IncludePreRelease = false, MaxVersions = 2 });

        // Sort order: version, ascending
        AssertAllowed(filter: filter, expected: ["1.1.0", "1.2.0"]);
    }

    [Fact]
    public void SelectAllowed_CountsDuplicatesOnce()
    {
        VersionFilter filter = new(new() { MaxVersions = 2 });

        // Sort order: version, descending, with the highest version duplicated
        IReadOnlySet<string> allowed = filter.SelectAllowed(["2.0.0", "2.0.0", "1.0.0", "0.5.0"]);

        // Sort order: ordinal, ascending
        string[] expected = ["1.0.0", "2.0.0"];
        Assert.Equal(expected: expected, actual: allowed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void SelectAllowed_KeepsEverything_WhenDisabled()
    {
        VersionFilter filter = new(new FilteringConfig());

        Assert.False(filter.IsEnabled, userMessage: "Expected the default filter to be disabled");
        AssertAllowed(filter: filter, expected: Versions);
    }

    [Theory]
    [InlineData(0, 100, false)]
    [InlineData(3, 2, false)]
    [InlineData(3, 3, true)]
    [InlineData(3, 4, true)]
    public static void HasEnough_DependsOnMaxVersions(int maxVersions, int candidates, bool expected)
    {
        VersionFilter filter = new(new() { MaxVersions = maxVersions });

        Assert.Equal(expected: expected, actual: filter.HasEnough(candidates));
    }

    [Theory]
    [InlineData(true, "1.0.0-beta", true)]
    [InlineData(false, "1.0.0-beta", false)]
    [InlineData(false, "1.0.0", true)]
    public static void IsCandidate_DependsOnIncludePreRelease(bool includePreRelease, string version, bool expected)
    {
        VersionFilter filter = new(new() { IncludePreRelease = includePreRelease });

        Assert.Equal(expected: expected, actual: filter.IsCandidate(version));
    }

    private static void AssertAllowed(VersionFilter filter, IEnumerable<string> expected)
    {
        IReadOnlySet<string> allowed = filter.SelectAllowed(Versions);

        Assert.Equal(expected: expected.Order(StringComparer.Ordinal), actual: allowed.Order(StringComparer.Ordinal));
    }
}
