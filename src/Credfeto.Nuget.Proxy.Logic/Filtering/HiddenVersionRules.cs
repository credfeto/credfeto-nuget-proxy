using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Credfeto.Nuget.Proxy.Logic.Filtering;

[StructLayout(LayoutKind.Auto)]
[DebuggerDisplay("AgeLimit: {AgeLimit} NewestSafeStable: {NewestSafeStable}")]
internal readonly record struct HiddenVersionRules(AgeLimit? AgeLimit, string? NewestSafeStable);
