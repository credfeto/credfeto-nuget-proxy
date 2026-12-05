using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public static class FlatContainerIndexFilter
{
    public static string? Filter(string json, VersionFilter filter, IReadOnlySet<string> tooYoung)
    {
        JsonObject? root = VersionListingJson.TryParseObject(json);

        if (root?["versions"] is not JsonArray versionNodes)
        {
            return null;
        }

        List<string> versions = [.. versionNodes.Select(VersionListingJson.GetString).OfType<string>()];

        if (versions.Count != versionNodes.Count)
        {
            return null;
        }

        IReadOnlySet<string> allowed = filter.SelectAllowed(
            versions.Where(version => !tooYoung.Contains(PackageVersionComparer.StripMetadata(version)))
        );

        root["versions"] = new JsonArray([.. versions.Where(allowed.Contains).Select(ToNode)]);

        return root.ToJsonString();
    }

    private static JsonNode? ToNode(string version)
    {
        return version;
    }
}
