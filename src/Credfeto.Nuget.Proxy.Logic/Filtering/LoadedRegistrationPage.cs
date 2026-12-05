using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

[DebuggerDisplay("Page: {Page} Leaves: {Leaves.Count}")]
internal sealed record LoadedRegistrationPage(JsonObject Page, IReadOnlyList<JsonNode> Leaves);
