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

    [GeneratedRegex(
        pattern: @"^/(?:[^/]+/)*[^/]*flatcontainer/[^/]+/index\.json$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex FlatContainerIndex();

    [GeneratedRegex(
        pattern: @"^/(?:[^/]+/)*registration[^/]*/[^/]+/index\.json$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex RegistrationIndex();

    [GeneratedRegex(
        pattern: @"^(?<package>/(?:[^/]+/)*registration[^/]*/[^/]+)/page/[^/]+/[^/]+\.json$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex RegistrationPage();
}
