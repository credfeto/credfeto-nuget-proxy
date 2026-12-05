using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public static class FlatContainerIndexFilter
{
    public static string? Filter(string json, VersionFilter filter)
    {
        JsonObject? root = VersionListingJson.TryParseObject(json);

        if (root?["versions"] is not JsonArray versionNodes)
        {
            return null;
        }

        List<string?> versions = [.. versionNodes.Select(VersionListingJson.GetString)];

        if (versions.Exists(version => version is null))
        {
            return null;
        }

        IReadOnlySet<string> allowed = filter.SelectAllowed(versions.OfType<string>());

        root["versions"] = new JsonArray([.. versions.OfType<string>().Where(allowed.Contains).Select(ToNode)]);

        return root.ToJsonString();
    }

    private static JsonNode? ToNode(string version)
    {
        return version;
    }
}
