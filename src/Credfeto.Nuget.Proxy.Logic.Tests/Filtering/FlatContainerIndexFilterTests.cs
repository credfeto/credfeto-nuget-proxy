using System;
using System.Collections.Frozen;
using Credfeto.Nuget.Proxy.Logic.Filtering;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Filtering;

public sealed class FlatContainerIndexFilterTests : LoggingTestBase
{
    private static readonly VersionFilter Filter = new(new() { IncludePreRelease = false, MaxVersions = 2 });

    public FlatContainerIndexFilterTests(ITestOutputHelper output)
        : base(output) { }

    [Fact]
    public void Filter_KeepsAllowedVersionsInUpstreamOrder()
    {
        const string UPSTREAM_JSON =
            """{"versions":["1.0.0","2.0.0-beta","2.0.0","3.0.0","3.1.0-rc.1"],"other":{"kept":true}}""";

        string? filtered = FlatContainerIndexFilter.Filter(
            json: UPSTREAM_JSON,
            filter: Filter,
            hidden: FrozenSet<string>.Empty
        );

        Assert.Equal(expected: """{"versions":["2.0.0","3.0.0"],"other":{"kept":true}}""", actual: filtered);
    }

    [Fact]
    public void Filter_DropsHiddenVersions_BeforeCountingMaxVersions()
    {
        const string UPSTREAM_JSON = """{"versions":["1.0.0","2.0.0","3.0.0+build.7","3.1.0-RC.1"]}""";

        // Sort order: ordinal, ascending; matched ignoring case and build metadata
        FrozenSet<string> hidden = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "3.0.0", "3.1.0-rc.1");

        string? filtered = FlatContainerIndexFilter.Filter(
            json: UPSTREAM_JSON,
            filter: new(new() { MaxVersions = 2 }),
            hidden: hidden
        );

        Assert.Equal(expected: """{"versions":["1.0.0","2.0.0"]}""", actual: filtered);
    }

    [Fact]
    public void Filter_DropsHiddenVersions_WithDefaultSettings()
    {
        const string UPSTREAM_JSON = """{"versions":["1.0.0","2.0.0-beta","2.0.0"]}""";

        // Sort order: ordinal, ascending
        FrozenSet<string> hidden = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "2.0.0");

        string? filtered = FlatContainerIndexFilter.Filter(json: UPSTREAM_JSON, filter: new(new()), hidden: hidden);

        Assert.Equal(expected: """{"versions":["1.0.0","2.0.0-beta"]}""", actual: filtered);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"other":[]}""")]
    [InlineData("""{"versions":"1.0.0"}""")]
    [InlineData("""{"versions":["1.0.0",2]}""")]
    [InlineData("""{"versions":["1.0.0",null]}""")]
    public static void Filter_ReturnsNull_WhenTheListingCannotBeRead(string json)
    {
        Assert.Null(FlatContainerIndexFilter.Filter(json: json, filter: Filter, hidden: FrozenSet<string>.Empty));
    }
}
