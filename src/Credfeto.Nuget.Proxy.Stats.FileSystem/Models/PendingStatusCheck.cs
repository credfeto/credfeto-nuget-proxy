using System.Collections.Generic;
using System.Diagnostics;

namespace Credfeto.Nuget.Proxy.Stats.FileSystem.Models;

[DebuggerDisplay("{PackageId}: {Versions.Count} versions")]
public sealed record PendingStatusCheck(string PackageId, IReadOnlyList<string> Versions);
