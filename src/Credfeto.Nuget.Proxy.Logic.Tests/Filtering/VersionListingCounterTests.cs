using Credfeto.Nuget.Proxy.Logic.Filtering;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Filtering;

public sealed class VersionListingCounterTests : LoggingTestBase
{
    public VersionListingCounterTests(ITestOutputHelper output)
        : base(output) { }

    [Theory]
    [InlineData(VersionListingKind.FLAT_CONTAINER_INDEX, """{"versions":["1.0.0","2.0.0","3.0.0"]}""", 3)]
    [InlineData(VersionListingKind.FLAT_CONTAINER_INDEX, """{"versions":[]}""", 0)]
    [InlineData(VersionListingKind.REGISTRATION_PAGE, """{"items":[{},{}]}""", 2)]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"items":[{"items":[{},{}]},{"items":[{}]}]}""", 3)]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"items":[{"count":4},{"items":[{}]}]}""", 5)]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"items":[]}""", 0)]
    public static void Count_ReturnsTheNumberOfVersions(VersionListingKind kind, string json, int expected)
    {
        Assert.Equal(expected: expected, actual: VersionListingCounter.Count(kind: kind, json: json));
    }

    [Theory]
    [InlineData(VersionListingKind.FLAT_CONTAINER_INDEX, "this is not json")]
    [InlineData(VersionListingKind.FLAT_CONTAINER_INDEX, """{"versions":"1.0.0"}""")]
    [InlineData(VersionListingKind.REGISTRATION_PAGE, """{"count":2}""")]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"count":1}""")]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"items":[{"items":[{}]},42]}""")]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"items":[{"items":[{}]},{"lower":"1.0.0"}]}""")]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"items":[{"count":-1}]}""")]
    [InlineData(VersionListingKind.REGISTRATION_INDEX, """{"items":[{"count":"3"}]}""")]
    [InlineData(VersionListingKind.NONE, """{"versions":["1.0.0"],"items":[{}]}""")]
    public static void Count_IsUnknown_WhenTheSizeCannotBeRead(VersionListingKind kind, string json)
    {
        Assert.Null(VersionListingCounter.Count(kind: kind, json: json));
    }
}
