using System;
using System.Text.Json;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Models.Tests.Models;

public sealed class StatsResponseTests : LoggingTestBase
{
    private static readonly DateTimeOffset FirstServed = new(
        year: 2026,
        month: 3,
        day: 1,
        hour: 12,
        minute: 0,
        second: 0,
        offset: TimeSpan.Zero
    );
    private static readonly DateTimeOffset LastServed = new(
        year: 2026,
        month: 3,
        day: 2,
        hour: 8,
        minute: 30,
        second: 0,
        offset: TimeSpan.Zero
    );

    public StatsResponseTests(ITestOutputHelper output)
        : base(output) { }

    private static StatsResponse CreateResponse()
    {
        return new(
            versions:
            [
                new(
                    PackageId: "Example.Package",
                    Version: "1.2.3",
                    Downloads: 42,
                    FirstServed: FirstServed,
                    LastServed: LastServed,
                    Status: new(
                        listed: true,
                        deprecated: false,
                        vulnerable: true,
                        severity: VulnerabilitySeverity.High,
                        sameMajorSafeVersionAvailable: true
                    ),
                    StatusChecked: LastServed
                ),
                new(
                    PackageId: "Other.Package",
                    Version: "2.0.0",
                    Downloads: 1,
                    FirstServed: FirstServed,
                    LastServed: FirstServed,
                    Status: PackageVersionStatus.Unknown,
                    StatusChecked: null
                ),
            ],
            filters: [new(PackageId: "Example.Package", Responses: 7, VersionsRemoved: 3, LastFiltered: LastServed)]
        );
    }

    [Fact]
    public void Serialise_ThenDeserialise_KeepsEveryValue()
    {
        StatsResponse original = CreateResponse();

        string json = JsonSerializer.Serialize(value: original, jsonTypeInfo: AppJsonContexts.Default.StatsResponse);
        StatsResponse? restored = JsonSerializer.Deserialize(
            json: json,
            jsonTypeInfo: AppJsonContexts.Default.StatsResponse
        );

        Assert.NotNull(restored);
        Assert.Equal(expected: original.Versions, actual: restored.Versions);
        Assert.Equal(expected: original.Filters, actual: restored.Filters);
    }

    [Fact]
    public void Serialise_WritesSeverityAsTextAndLeavesOutUnknownValues()
    {
        string json = JsonSerializer.Serialize(
            value: CreateResponse(),
            jsonTypeInfo: AppJsonContexts.Default.StatsResponse
        );

        Assert.Contains(
            expectedSubstring: "\"severity\":\"High\"",
            actualString: json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.Contains(
            expectedSubstring: "\"status\":{}",
            actualString: json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            expectedSubstring: "isKnown",
            actualString: json,
            comparisonType: StringComparison.Ordinal
        );
        Assert.DoesNotContain(
            expectedSubstring: "statusChecked\":null",
            actualString: json,
            comparisonType: StringComparison.Ordinal
        );
    }
}
