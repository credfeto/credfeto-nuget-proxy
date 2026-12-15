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
        ILogger<StandardJsonIndexTransformer> logger
    )
        : base(
            config: config,
            jsonDownloader: jsonDownloader,
            currentTimeSource: currentTimeSource,
            statsRecorder: statsRecorder,
            indexReplacement: false,
            logger: logger
        ) { }

    public bool IsNuget => false;
}
