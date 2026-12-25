using System.Text.RegularExpressions;

namespace Credfeto.Nuget.Proxy.Extensions;

public static partial class PackageIds
{
    private const RegexOptions OPTIONS =
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase;

    private const int TIMEOUT_MILLISECONDS = 1000;

    public static bool IsValid(string packageId)
    {
        // Only a well-formed package id is used in an upstream path or recorded, so ".." and escapes cannot steer either
        return PackageId().IsMatch(packageId);
    }

    [GeneratedRegex(pattern: @"^\w+(?:[.-]\w+)*?$", options: OPTIONS, matchTimeoutMilliseconds: TIMEOUT_MILLISECONDS)]
    private static partial Regex PackageId();
}
