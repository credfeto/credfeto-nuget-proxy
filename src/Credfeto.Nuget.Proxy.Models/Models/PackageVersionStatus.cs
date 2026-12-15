using System.Diagnostics;
using System.Text.Json.Serialization;
using Credfeto.Nuget.Proxy.Models.Config;

namespace Credfeto.Nuget.Proxy.Models.Models;

[DebuggerDisplay(
    "Listed: {Listed} Deprecated: {Deprecated} Vulnerable: {Vulnerable} Severity: {Severity} SameMajorSafeVersionAvailable: {SameMajorSafeVersionAvailable}"
)]
public readonly record struct PackageVersionStatus
{
    [JsonConstructor]
    public PackageVersionStatus(
        bool? listed,
        bool? deprecated,
        bool? vulnerable,
        VulnerabilitySeverity? severity,
        bool? sameMajorSafeVersionAvailable
    )
    {
        this.Listed = listed;
        this.Deprecated = deprecated;
        this.Vulnerable = vulnerable;
        this.Severity = severity;
        this.SameMajorSafeVersionAvailable = sameMajorSafeVersionAvailable;
    }

    // Every field is null when the registration data could not be read, so an unknown status is never reported as safe
    public static PackageVersionStatus Unknown { get; } =
        new(listed: null, deprecated: null, vulnerable: null, severity: null, sameMajorSafeVersionAvailable: null);

    public bool? Listed { get; }

    public bool? Deprecated { get; }

    public bool? Vulnerable { get; }

    [JsonConverter(typeof(JsonStringEnumConverter<VulnerabilitySeverity>))]
    public VulnerabilitySeverity? Severity { get; }

    public bool? SameMajorSafeVersionAvailable { get; }

    [JsonIgnore]
    public bool IsKnown => this.Listed is not null;
}
