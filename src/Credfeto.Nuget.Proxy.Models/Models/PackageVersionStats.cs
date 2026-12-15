using System;
using System.Diagnostics;

namespace Credfeto.Nuget.Proxy.Models.Models;

[DebuggerDisplay("{PackageId} {Version}: {Downloads}")]
public sealed record PackageVersionStats(
    string PackageId,
    string Version,
    long Downloads,
    DateTimeOffset FirstServed,
    DateTimeOffset LastServed,
    PackageVersionStatus Status,
    DateTimeOffset? StatusChecked
);
