using System.Linq;
using System.Text.Json.Nodes;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

public static class VersionListingCounter
{
    public static int? Count(VersionListingKind kind, string json)
    {
        JsonObject? listing = VersionListingJson.TryParseObject(json);

        if (listing is null)
        {
            return null;
        }

        return kind switch
        {
            VersionListingKind.FLAT_CONTAINER_INDEX => (listing["versions"] as JsonArray)?.Count,
            VersionListingKind.REGISTRATION_INDEX => CountRegistrationIndex(listing),
            VersionListingKind.REGISTRATION_PAGE => (listing["items"] as JsonArray)?.Count,
            _ => null,
        };
    }

    private static int? CountRegistrationIndex(JsonObject index)
    {
        if (index["items"] is not JsonArray pages)
        {
            return null;
        }

        int?[] counts = [.. pages.Select(CountPage)];

        // A page whose size cannot be read makes the total unknown rather than wrong
        return counts.Any(count => count is null) ? null : counts.Sum();
    }

    private static int? CountPage(JsonNode? page)
    {
        if (page is not JsonObject pageObject)
        {
            return null;
        }

        // Inline leaves are counted directly; a page that is only linked carries its size in count
        return pageObject["items"] is JsonArray leaves ? leaves.Count : ReadCount(pageObject["count"]);
    }

    private static int? ReadCount(JsonNode? count)
    {
        return count is JsonValue value && value.TryGetValue(out int number) && number >= 0 ? number : null;
    }
}
