using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Server.Helpers;
using FunFair.Test.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace Credfeto.Nuget.Proxy.Server.Tests.Helpers;

public sealed class EndpointsTests : LoggingTestBase
{
    public EndpointsTests(ITestOutputHelper output)
        : base(output) { }

    [Fact]
    public async Task PingReturnsPongAsJsonAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using (WebApplication app = BuildApp())
        {
            await app.StartAsync(cancellationToken);

            using (HttpClient client = app.GetTestClient())
            {
                using (
                    HttpResponseMessage response = await client.GetAsync(
                        requestUri: new Uri(uriString: "/ping", uriKind: UriKind.Relative),
                        cancellationToken: cancellationToken
                    )
                )
                {
                    string body = await response.Content.ReadAsStringAsync(cancellationToken);
                    this.Output.WriteLine(body);

                    Assert.Equal(expected: HttpStatusCode.OK, actual: response.StatusCode);
                    Assert.Equal(expected: "application/json", actual: response.Content.Headers.ContentType?.MediaType);

                    using (JsonDocument document = JsonDocument.Parse(body))
                    {
                        Assert.Equal(expected: "Pong!", actual: document.RootElement.GetProperty("value").GetString());
                    }
                }
            }

            await app.StopAsync(cancellationToken);
        }
    }

    private static WebApplication BuildApp()
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();

        return builder.Build().ConfigureEndpoints();
    }
}
