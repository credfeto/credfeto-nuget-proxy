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

        string? filtered = FlatContainerIndexFilter.Filter(json: UPSTREAM_JSON, filter: Filter);

        Assert.Equal(expected: """{"versions":["2.0.0","3.0.0"],"other":{"kept":true}}""", actual: filtered);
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
        Assert.Null(FlatContainerIndexFilter.Filter(json: json, filter: Filter));
    }
}
