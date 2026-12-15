using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Credfeto.Nuget.Proxy.Middleware;

internal static partial class NupkgPath
{
    private const RegexOptions OPTIONS =
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;

    private const int TIMEOUT_MILLISECONDS = 1000;

    public static bool TryParse(
        string path,
        [NotNullWhen(true)] out string? packageId,
        [NotNullWhen(true)] out string? version
    )
    {
        Match match = PackagePath().Match(path);

        if (match.Success)
        {
            string id = match.Groups["id"].Value;
            string ver = match.Groups["version"].Value;

            // The file name must repeat the folder id and version, so a crafted path cannot record a different package
            if (
                PackageId().IsMatch(id)
                && PackageVersion().IsMatch(ver)
                && StringComparer.OrdinalIgnoreCase.Equals(x: match.Groups["file"].Value, y: id + "." + ver)
            )
            {
                packageId = id;
                version = ver;

                return true;
            }
        }

        packageId = null;
        version = null;

        return false;
    }

    [GeneratedRegex(
        pattern: @"^/(?:[^/]+/)*(?<id>[^/]+)/(?<version>[^/]+)/(?<file>[^/]+)\.nupkg$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex PackagePath();

    [GeneratedRegex(pattern: @"^\w+(?:[.-]\w+)*$", options: OPTIONS, matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS)]
    private static partial Regex PackageId();

    [GeneratedRegex(
        pattern: @"^\d+(?:\.\d+){1,3}(?:-[0-9a-z-]+(?:\.[0-9a-z-]+)*)?$",
        options: OPTIONS,
        matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS
    )]
    private static partial Regex PackageVersion();
}
