using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

internal static class VersionListingJson
{
    public static JsonObject? TryParseObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject;
        }
        catch (JsonException)
        {
            // Unparseable upstream JSON is passed through unfiltered rather than failing the request
            return null;
        }
    }

    public static string? GetString(JsonNode? node)
    {
        return node is JsonValue value && value.TryGetValue(out string? text) ? text : null;
    }

    public static List<JsonNode> Detach(JsonArray array)
    {
        List<JsonNode> nodes = [.. array.OfType<JsonNode>()];

        // Nodes can only have one parent, so they are released before being added to a rebuilt array
        array.Clear();

        return nodes;
    }
}
