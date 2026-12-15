using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Models.Tests.Models;

public sealed class PackageVersionStatusTests : LoggingTestBase
{
    public PackageVersionStatusTests(ITestOutputHelper output)
        : base(output) { }

    [Fact]
    public void Unknown_HasNoValuesAndIsNotKnown()
    {
        PackageVersionStatus status = PackageVersionStatus.Unknown;

        Assert.Null(status.Listed);
        Assert.Null(status.Deprecated);
        Assert.Null(status.Vulnerable);
        Assert.Null(status.Severity);
        Assert.Null(status.SameMajorSafeVersionAvailable);
        Assert.False(condition: status.IsKnown, userMessage: "An unknown status must never be reported as known");
    }

    [Fact]
    public void Constructor_SetsEveryValue()
    {
        PackageVersionStatus status = new(
            listed: false,
            deprecated: true,
            vulnerable: true,
            severity: VulnerabilitySeverity.Critical,
            sameMajorSafeVersionAvailable: false
        );

        Assert.Equal(expected: false, actual: status.Listed);
        Assert.Equal(expected: true, actual: status.Deprecated);
        Assert.Equal(expected: true, actual: status.Vulnerable);
        Assert.Equal(expected: VulnerabilitySeverity.Critical, actual: status.Severity);
        Assert.Equal(expected: false, actual: status.SameMajorSafeVersionAvailable);
        Assert.True(condition: status.IsKnown, userMessage: "A status read from the registration is known");
    }

    [Fact]
    public void IsKnown_DependsOnlyOnWhetherTheListingWasRead()
    {
        PackageVersionStatus status = new(
            listed: true,
            deprecated: null,
            vulnerable: null,
            severity: null,
            sameMajorSafeVersionAvailable: null
        );

        Assert.True(condition: status.IsKnown, userMessage: "A status with a listing is known");
    }
}
