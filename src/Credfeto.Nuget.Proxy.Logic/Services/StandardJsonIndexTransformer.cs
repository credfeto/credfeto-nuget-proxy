using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Date.Interfaces;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Stats.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Credfeto.Nuget.Proxy.Logic.Services;

public sealed class StandardJsonIndexTransformer : JsonIndexTransformerBase, IJsonTransformer
{
    public StandardJsonIndexTransformer(
        IOptions<ProxyServerConfig> config,
        IJsonDownloader jsonDownloader,
        ICurrentTimeSource currentTimeSource,
        IStatsRecorder statsRecorder,
        ILoggerFactory loggerFactory,
        ILogger<StandardJsonIndexTransformer> logger
    )
        : base(
            config: config,
            jsonDownloader: jsonDownloader,
            currentTimeSource: currentTimeSource,
            statsRecorder: statsRecorder,
            loggerFactory: loggerFactory,
            logger: logger
        ) { }

    protected override ValueTask<(bool Match, JsonResult? Result)> DoIndexReplacementAsync(
        string path,
        ProductInfoHeaderValue? userAgent,
        CancellationToken cancellationToken
    )
    {
        return ValueTask.FromResult(NoMatch);
    }

    public bool IsNuget => false;
}
