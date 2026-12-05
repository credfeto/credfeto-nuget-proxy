using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

[StructLayout(LayoutKind.Auto)]
[DebuggerDisplay("Now: {Now} Cutoff: {Cutoff}")]
internal readonly record struct AgeLimit(DateTimeOffset Now, DateTimeOffset Cutoff);
