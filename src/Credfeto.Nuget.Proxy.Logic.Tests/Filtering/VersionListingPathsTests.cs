using Credfeto.Nuget.Proxy.Logic.Filtering;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Filtering;

public sealed class VersionListingPathsTests : LoggingTestBase
{
    public VersionListingPathsTests(ITestOutputHelper output)
        : base(output) { }

    [Theory]
    [InlineData("/v3-flatcontainer/newtonsoft.json/index.json", VersionListingKind.FLAT_CONTAINER_INDEX)]
    [InlineData("/v3/flatcontainer/newtonsoft.json/index.json", VersionListingKind.FLAT_CONTAINER_INDEX)]
    [InlineData("/V3-FLATCONTAINER/Newtonsoft.Json/INDEX.JSON", VersionListingKind.FLAT_CONTAINER_INDEX)]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/index.json", VersionListingKind.REGISTRATION_INDEX)]
    [InlineData("/v3/registration5-semver1/newtonsoft.json/index.json", VersionListingKind.REGISTRATION_INDEX)]
    [InlineData(
        "/v3/registration5-gz-semver2/newtonsoft.json/page/1.0.0/2.0.0.json",
        VersionListingKind.REGISTRATION_PAGE
    )]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/1.0.0.json", VersionListingKind.NONE)]
    [InlineData("/v3-flatcontainer/newtonsoft.json/1.0.0/newtonsoft.json.1.0.0.nupkg", VersionListingKind.NONE)]
    [InlineData("/v3/index.json", VersionListingKind.NONE)]
    [InlineData("/v3/catalog0/index.json", VersionListingKind.NONE)]
    [InlineData("/v3/vulnerabilities/index.json", VersionListingKind.NONE)]
    [InlineData("/flatcontainer/newtonsoft.json/index.json", VersionListingKind.FLAT_CONTAINER_INDEX)]
    [InlineData("/a/b/c/v3-flatcontainer/newtonsoft.json/index.json", VersionListingKind.FLAT_CONTAINER_INDEX)]
    [InlineData("/v3//flatcontainer/newtonsoft.json/index.json", VersionListingKind.NONE)]
    [InlineData("v3-flatcontainer/newtonsoft.json/index.json", VersionListingKind.NONE)]
    [InlineData("/v3-flatcontainer/index.json", VersionListingKind.NONE)]
    [InlineData("/v3-flatcontainer/newtonsoft.json/index.json/extra", VersionListingKind.NONE)]
    [InlineData("/registration5/newtonsoft.json/index.json", VersionListingKind.REGISTRATION_INDEX)]
    [InlineData("/a/b/registration5-gz-semver2/newtonsoft.json/index.json", VersionListingKind.REGISTRATION_INDEX)]
    [InlineData("/V3/REGISTRATION5-SEMVER1/Newtonsoft.Json/INDEX.JSON", VersionListingKind.REGISTRATION_INDEX)]
    [InlineData("/v3/registration5-semver1/index.json", VersionListingKind.NONE)]
    [InlineData("/registration5/newtonsoft.json/page/1.0.0/2.0.0.json", VersionListingKind.REGISTRATION_PAGE)]
    [InlineData(
        "/a/registration-old/v3/registration5/newtonsoft.json/page/1.0.0/2.0.0.json",
        VersionListingKind.REGISTRATION_PAGE
    )]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/page/1.0.0.json", VersionListingKind.NONE)]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/page/1.0.0/2.0.0.txt", VersionListingKind.NONE)]
    public static void Classify_IdentifiesVersionListings(string path, VersionListingKind expected)
    {
        Assert.Equal(expected: expected, actual: VersionListingPaths.Classify(path));
    }

    [Theory]
    [InlineData("/v3-flatcontainer/Newtonsoft.Json/index.json", "Newtonsoft.Json")]
    [InlineData("/v3/flatcontainer/my-package_2/index.json", "my-package_2")]
    [InlineData("/v3-flatcontainer/../index.json", null)]
    [InlineData("/v3-flatcontainer/%2e%2e/index.json", null)]
    [InlineData("/v3-flatcontainer/.hidden/index.json", null)]
    [InlineData("/v3-flatcontainer/newtonsoft.json/1.0.0/newtonsoft.json.1.0.0.nupkg", null)]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/index.json", null)]
    [InlineData("/a/b/v3-flatcontainer/Newtonsoft.Json/index.json", "Newtonsoft.Json")]
    [InlineData("/flatcontainer/flatcontainer/index.json", "flatcontainer")]
    public static void FlatContainerPackageId_ReturnsOnlyWellFormedPackageIds(string path, string? expected)
    {
        Assert.Equal(expected: expected, actual: VersionListingPaths.FlatContainerPackageId(path));
    }

    [Theory]
    [InlineData("/v3-flatcontainer/Newtonsoft.Json/index.json", "Newtonsoft.Json")]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/index.json", "newtonsoft.json")]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/page/1.0.0/2.0.0.json", "newtonsoft.json")]
    [InlineData("/v3-flatcontainer/newtonsoft.json/1.0.0/newtonsoft.json.1.0.0.nupkg", null)]
    [InlineData("/v3/registration5-gz-semver2/newtonsoft.json/1.0.0.json", null)]
    [InlineData("/v3/index.json", null)]
    [InlineData("/a/registration-old/v3/registration5/newtonsoft.json/page/1.0.0/2.0.0.json", "newtonsoft.json")]
    [InlineData("/registration5/registration5/index.json", "registration5")]
    public static void ListingPackageId_ReturnsThePackageOfEachVersionListing(string path, string? expected)
    {
        Assert.Equal(expected: expected, actual: VersionListingPaths.ListingPackageId(path));
    }

    [Theory]
    [InlineData(
        "/v3/registration5-gz-semver2/newtonsoft.json/page/1.0.0/2.0.0.json",
        "/v3/registration5-gz-semver2/newtonsoft.json/index.json"
    )]
    [InlineData(
        "/a/registration-old/v3/registration5/Newtonsoft.Json/PAGE/1.0.0/2.0.0.JSON",
        "/a/registration-old/v3/registration5/Newtonsoft.Json/index.json"
    )]
    [InlineData("/registration5/newtonsoft.json/page/1.0.0/2.0.0.json", "/registration5/newtonsoft.json/index.json")]
    [InlineData(
        "/v3/registration5-gz-semver2/newtonsoft.json/index.json",
        "/v3/registration5-gz-semver2/newtonsoft.json/index.json"
    )]
    public static void RegistrationIndexPathForPage_ReturnsThePackageIndex(string pagePath, string expected)
    {
        Assert.Equal(expected: expected, actual: VersionListingPaths.RegistrationIndexPathForPage(pagePath));
    }
}
