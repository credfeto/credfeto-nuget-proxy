using System;
using System.Diagnostics;

namespace Credfeto.Nuget.Proxy.Models.Models;

[DebuggerDisplay("{PackageId}: {Responses} responses, {VersionsRemoved} versions removed")]
public sealed record PackageFilterStats(
    string PackageId,
    long Responses,
    long VersionsRemoved,
    DateTimeOffset LastFiltered
);
