using Credfeto.Nuget.Proxy.Logic.Filtering;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Filtering;

public sealed class PackageVersionComparerTests : LoggingTestBase
{
    public PackageVersionComparerTests(ITestOutputHelper output)
        : base(output) { }

    [Theory]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.0.0", "2.0.0")]
    [InlineData("1.0.0-beta", "1.0.0")]
    [InlineData("1.0.0-alpha", "1.0.0-beta")]
    [InlineData("1.0.0-1", "1.0.0-alpha")]
    [InlineData("1.0.0-2", "1.0.0-10")]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [InlineData("1.2.3", "1.2.3.1")]
    [InlineData("1.2.3.4", "1.2.3.5")]
    [InlineData("1.0", "1.0.1")]
    [InlineData("99999999999999999999.0.0", "100000000000000000000.0.0")]
    [InlineData("not-a-version", "0.0.1")]
    [InlineData("1.0.0.0.0", "0.0.1")]
    [InlineData("1.0.0-", "0.0.1")]
    [InlineData("1.0.0-beta..1", "0.0.1")]
    [InlineData("", "0.0.1")]
    [InlineData("abc", "abd")]
    public static void Compare_OrdersLowerBeforeHigher(string lower, string higher)
    {
        Assert.True(
            PackageVersionComparer.Instance.Compare(x: lower, y: higher) < 0,
            userMessage: $"Expected {lower} to rank below {higher}"
        );
        Assert.True(
            PackageVersionComparer.Instance.Compare(x: higher, y: lower) > 0,
            userMessage: $"Expected {higher} to rank above {lower}"
        );
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData("1.0.0", "1.0.0.0")]
    [InlineData("1.0.0", "1.0.0+build.5")]
    [InlineData("1.0.0-BETA", "1.0.0-beta")]
    [InlineData("01.0.0", "1.0.0")]
    public static void Compare_TreatsEquivalentVersionsAsEqual(string x, string y)
    {
        Assert.Equal(expected: 0, actual: PackageVersionComparer.Instance.Compare(x: x, y: y));
    }

    [Theory]
    [InlineData("1.0.0", false)]
    [InlineData("1.0.0+build-5", false)]
    [InlineData("1.0.0-beta", true)]
    [InlineData("1.0.0-beta+build", true)]
    [InlineData("1.0.0-BETA+sha", true)]
    public static void IsPreRelease_DetectsPreReleaseVersions(string version, bool expected)
    {
        Assert.Equal(expected: expected, actual: PackageVersionComparer.IsPreRelease(version));
    }
}
