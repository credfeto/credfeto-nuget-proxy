using System.Text.RegularExpressions;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public static partial class VersionListingPaths
{
    private const RegexOptions OPTIONS =
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;

    private const int TIMEOUT_MILLISECONDS = 1000;

    public static VersionListingKind Classify(string path)
    {
        if (FlatContainerIndex().IsMatch(path))
        {
            return VersionListingKind.FLAT_CONTAINER_INDEX;
        }

        if (RegistrationIndex().IsMatch(path))
        {
            return VersionListingKind.REGISTRATION_INDEX;
        }

        return RegistrationPage().IsMatch(path) ? VersionListingKind.REGISTRATION_PAGE : VersionListingKind.NONE;
    }

    public static string RegistrationIndexPathForPage(string pagePath)
    {
        return RegistrationPage().Replace(input: pagePath, replacement: "${package}/index.json");
    }

    public static string? FlatContainerPackageId(string path)
    {
        Match match = FlatContainerIndex().Match(path);

        if (!match.Success)
        {
            return null;
        }

        string packageId = match.Groups["id"].Value;

        // Only a well-formed package id is used to build another upstream path, so ".." and escapes cannot steer it
        return IsPackageId(packageId) ? packageId : null;
    }

    public static bool IsPackageId(string packageId)
    {
        return PackageId().IsMatch(packageId);
    }

    public static string? ListingPackageId(string path)
    {
        Match match = FlatContainerIndex().Match(path);

        if (!match.Success)
        {
            match = RegistrationIndex().Match(path);
        }

        if (!match.Success)
        {
            match = RegistrationPage().Match(path);
        }

        return match.Success ? match.Groups["id"].Value : null;
    }

    [GeneratedRegex(pattern: @"^\w+(?:[.-]\w+)*$", options: OPTIONS, matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS)]
    private static partial Regex PackageId();

    [GeneratedRegex(
        pattern: @"^/(?:[^/]+/)*[^/]*flatcontainer/(?<id>[^/]+)/index\.json$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex FlatContainerIndex();

    [GeneratedRegex(
        pattern: @"^/(?:[^/]+/)*registration[^/]*/(?<id>[^/]+)/index\.json$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex RegistrationIndex();

    [GeneratedRegex(
        pattern: @"^(?<package>/(?:[^/]+/)*registration[^/]*/(?<id>[^/]+))/page/[^/]+/[^/]+\.json$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex RegistrationPage();
}
