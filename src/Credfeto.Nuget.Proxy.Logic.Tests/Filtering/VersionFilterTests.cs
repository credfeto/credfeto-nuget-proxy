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
        string[] actual = [.. allowed.Order(StringComparer.Ordinal)];
        Assert.Equal(expected: expected, actual: actual);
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

    [Theory]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(1, true)]
    public static void HasMinAge_DependsOnMinAge(long minAgeTicks, bool expected)
    {
        VersionFilter filter = new(new() { MinAge = TimeSpan.FromTicks(minAgeTicks) });

        Assert.Equal(expected: expected, actual: filter.HasMinAge);
    }

    [Fact]
    public void GetPublishedCutoff_IsNull_WhenMinAgeIsNotSet()
    {
        VersionFilter filter = new(new FilteringConfig());

        Assert.Null(filter.GetPublishedCutoff(DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void GetPublishedCutoff_IsMinAgeBeforeNow()
    {
        VersionFilter filter = new(new() { MinAge = TimeSpan.FromDays(7) });

        DateTimeOffset? cutoff = filter.GetPublishedCutoff(DateTimeOffset.UnixEpoch);

        Assert.Equal(expected: DateTimeOffset.UnixEpoch - TimeSpan.FromDays(7), actual: cutoff);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public static void GetPublishedCutoff_IsTheEarliestTime_WhenMinAgeReachesBeforeIt(long extraTicks)
    {
        DateTimeOffset now = DateTimeOffset.MinValue + TimeSpan.FromDays(1);
        VersionFilter filter = new(new() { MinAge = TimeSpan.FromDays(1) + TimeSpan.FromTicks(extraTicks - 1) });

        Assert.Equal(expected: DateTimeOffset.MinValue, actual: filter.GetPublishedCutoff(now));
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public static void IsTooYoung_IsTrue_OnlyWhenPublishedAfterTheCutoff(long offsetTicks, bool expected)
    {
        DateTimeOffset cutoff = DateTimeOffset.UnixEpoch;

        Assert.Equal(
            expected: expected,
            actual: VersionFilter.IsTooYoung(published: cutoff + TimeSpan.FromTicks(offsetTicks), cutoff: cutoff)
        );
    }

    [Theory]
    [InlineData("Credfeto.Example", "Credfeto.Example", true)]
    [InlineData("credfeto.example", "Credfeto.Example", true)]
    [InlineData("Credfeto.*", "Credfeto.Example", true)]
    [InlineData("credfeto.*", "CREDFETO.EXAMPLE", true)]
    [InlineData("*", "Credfeto.Example", true)]
    [InlineData("Credfeto.Example", "Credfeto.Example.Extra", false)]
    [InlineData("Credfeto.Example", "Credfeto.Exampl", false)]
    [InlineData("Credfeto.*", "Credfeto", false)]
    [InlineData("Other.*", "Credfeto.Example", false)]
    [InlineData("*.Example", "Credfeto.Example", false)]
    public static void IsMinAgeExempt_MatchesExactIdsAndTrailingWildcardPrefixes(
        string pattern,
        string packageId,
        bool expected
    )
    {
        VersionFilter filter = new(new() { MinAgeExempt = [pattern] });

        Assert.Equal(expected: expected, actual: filter.IsMinAgeExempt(packageId));
    }

    [Fact]
    public void IsMinAgeExempt_MatchesAnyListedPattern()
    {
        // Sort order: ordinal, ascending
        VersionFilter filter = new(new() { MinAgeExempt = ["Credfeto.*", "Newtonsoft.Json"] });

        Assert.True(filter.IsMinAgeExempt("newtonsoft.json"), userMessage: "Expected the second pattern to match");
    }

    [Fact]
    public void IsMinAgeExempt_IsFalse_ByDefault()
    {
        VersionFilter filter = new(new() { MinAge = TimeSpan.FromDays(7) });

        Assert.False(filter.IsMinAgeExempt("Credfeto.Example"), userMessage: "Expected no package to be exempt");
    }

    [Fact]
    public void WithoutMinAge_DropsOnlyMinAge()
    {
        VersionFilter filter = new VersionFilter(
            new()
            {
                IncludePreRelease = false,
                MaxVersions = 2,
                MinAge = TimeSpan.FromDays(7),
            }
        ).WithoutMinAge();

        Assert.False(filter.HasMinAge, userMessage: "Expected MinAge to be lifted");
        Assert.Equal(expected: TimeSpan.Zero, actual: filter.MinAge);
        Assert.Null(filter.GetPublishedCutoff(DateTimeOffset.UnixEpoch));
        Assert.True(filter.IsEnabled, userMessage: "Expected the other settings to keep filtering enabled");

        // Sort order: version, ascending
        AssertAllowed(filter: filter, expected: ["1.1.0", "1.2.0"]);
    }

    [Fact]
    public void WithoutMinAge_IsDisabled_WhenMinAgeIsTheOnlySetting()
    {
        VersionFilter filter = new VersionFilter(new() { MinAge = TimeSpan.FromDays(7) }).WithoutMinAge();

        Assert.False(filter.IsEnabled, userMessage: "Expected nothing left to filter");
    }

    [Fact]
    public void WithoutMinAge_KeepsTheExemptions()
    {
        VersionFilter filter = new VersionFilter(new() { MinAgeExempt = ["Credfeto.*"] }).WithoutMinAge();

        Assert.True(filter.IsMinAgeExempt("Credfeto.Example"), userMessage: "Expected the exemptions to be kept");
    }

    private static void AssertAllowed(VersionFilter filter, IEnumerable<string> expected)
    {
        IReadOnlySet<string> allowed = filter.SelectAllowed(Versions);

        Assert.Equal(expected: expected.Order(StringComparer.Ordinal), actual: allowed.Order(StringComparer.Ordinal));
    }
}
