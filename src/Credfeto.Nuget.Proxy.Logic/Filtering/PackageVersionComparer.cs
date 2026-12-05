using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public sealed class PackageVersionComparer : IComparer<string>
{
    // NuGet allows legacy four part versions such as 1.2.142.1836 alongside SemVer's three parts
    private const int MAX_NUMERIC_PARTS = 4;

    private PackageVersionComparer() { }

    public static IComparer<string> Instance { get; } = new PackageVersionComparer();

    public int Compare(string? x, string? y)
    {
        bool xParsed = TryParse(version: x, out string[]? xNumbers, out string[]? xPreRelease);
        bool yParsed = TryParse(version: y, out string[]? yNumbers, out string[]? yPreRelease);

        // Versions that cannot be parsed rank below every valid version, so a top-N selection never prefers them
        if (xNumbers is null || xPreRelease is null || yNumbers is null || yPreRelease is null)
        {
            return CompareUnparsed(x: x, xParsed: xParsed, y: y, yParsed: yParsed);
        }

        int numbers = CompareNumbers(x: xNumbers, y: yNumbers);

        return numbers != 0 ? numbers : ComparePreRelease(x: xPreRelease, y: yPreRelease);
    }

    public static bool IsPreRelease(string version)
    {
        return StripMetadata(version).Contains('-', StringComparison.Ordinal);
    }

    private static int CompareUnparsed(string? x, bool xParsed, string? y, bool yParsed)
    {
        if (xParsed)
        {
            return 1;
        }

        if (yParsed)
        {
            return -1;
        }

        return StringComparer.OrdinalIgnoreCase.Compare(x: x, y: y);
    }

    private static int CompareNumbers(string[] x, string[] y)
    {
        for (int index = 0; index < MAX_NUMERIC_PARTS; ++index)
        {
            int part = CompareNumeric(x: NumericPart(parts: x, index: index), y: NumericPart(parts: y, index: index));

            if (part != 0)
            {
                return part;
            }
        }

        return 0;
    }

    private static string NumericPart(string[] parts, int index)
    {
        return index < parts.Length ? parts[index] : "0";
    }

    private static int ComparePreRelease(string[] x, string[] y)
    {
        // A release (no pre-release identifiers) ranks above any pre-release of the same numeric version
        if (x.Length == 0 || y.Length == 0)
        {
            return y.Length.CompareTo(x.Length);
        }

        int common = Math.Min(val1: x.Length, val2: y.Length);

        for (int index = 0; index < common; ++index)
        {
            int identifier = CompareIdentifier(x: x[index], y: y[index]);

            if (identifier != 0)
            {
                return identifier;
            }
        }

        return x.Length.CompareTo(y.Length);
    }

    private static int CompareIdentifier(string x, string y)
    {
        bool xNumeric = IsNumeric(x);
        bool yNumeric = IsNumeric(y);

        if (xNumeric && yNumeric)
        {
            return CompareNumeric(x: x, y: y);
        }

        if (xNumeric)
        {
            return -1;
        }

        return yNumeric ? 1 : StringComparer.OrdinalIgnoreCase.Compare(x: x, y: y);
    }

    private static int CompareNumeric(string x, string y)
    {
        // Compared as digit strings so arbitrarily large values never overflow
        string xTrimmed = x.TrimStart('0');
        string yTrimmed = y.TrimStart('0');

        int length = xTrimmed.Length.CompareTo(yTrimmed.Length);

        return length != 0 ? length : StringComparer.Ordinal.Compare(x: xTrimmed, y: yTrimmed);
    }

    private static bool TryParse(
        string? version,
        [NotNullWhen(true)] out string[]? numbers,
        [NotNullWhen(true)] out string[]? preRelease
    )
    {
        numbers = null;
        preRelease = null;

        if (string.IsNullOrWhiteSpace(version))
        {
            return false;
        }

        string release = StripMetadata(version);
        int dash = release.IndexOf('-', StringComparison.Ordinal);

        string[] numericParts = (dash < 0 ? release : release[..dash]).Split('.');
        string[] preReleaseParts = dash < 0 ? [] : release[(dash + 1)..].Split('.');

        if (
            numericParts.Length > MAX_NUMERIC_PARTS
            || !numericParts.All(IsNumeric)
            || !preReleaseParts.All(IsIdentifier)
        )
        {
            return false;
        }

        numbers = numericParts;
        preRelease = preReleaseParts;

        return true;
    }

    private static string StripMetadata(string version)
    {
        int plus = version.IndexOf('+', StringComparison.Ordinal);

        return plus < 0 ? version : version[..plus];
    }

    private static bool IsNumeric(string value)
    {
        return value.Length != 0 && value.All(char.IsAsciiDigit);
    }

    private static bool IsIdentifier(string value)
    {
        return value.Length != 0 && value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
    }
}
