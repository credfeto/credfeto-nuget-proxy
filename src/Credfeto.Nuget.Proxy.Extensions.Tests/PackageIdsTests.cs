using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Extensions.Tests;

public sealed class PackageIdsTests : LoggingTestBase
{
    public PackageIdsTests(ITestOutputHelper output)
        : base(output) { }

    [Theory]
    [InlineData("Example")]
    [InlineData("Example.Package")]
    [InlineData("Example-Package.Core_2")]
    [InlineData("A.B.C.D-E.F")]
    [InlineData("_")]
    public static void IsValid_IsTrue_ForAWellFormedId(string packageId)
    {
        Assert.True(PackageIds.IsValid(packageId), userMessage: packageId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("..")]
    [InlineData(".Example")]
    [InlineData("Example.")]
    [InlineData("Example..Package")]
    [InlineData("Example/Package")]
    [InlineData("Example%2FPackage")]
    [InlineData("Example Package")]
    [InlineData("-Example")]
    [InlineData("Example-")]
    [InlineData("Example.-Package")]
    [InlineData("Example.Package.Core.")]
    public static void IsValid_IsFalse_ForAMalformedId(string packageId)
    {
        Assert.False(PackageIds.IsValid(packageId), userMessage: packageId);
    }
}
