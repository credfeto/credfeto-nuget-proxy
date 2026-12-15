using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Index.Transformer.Interfaces;
using Credfeto.Nuget.Proxy.Logic.Services;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Package.Storage.Interfaces;
using FunFair.Test.Common;
using FunFair.Test.Infrastructure.Mocks;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;

namespace Credfeto.Nuget.Proxy.Logic.Tests.Services;

public sealed class NupkgSourceTests : LoggingFolderCleanupTestBase
{
    private static readonly ProxyServerConfig Config = new()
    {
        UpstreamUrls = ["https://api.nuget.org"],
        PublicUrl = new("https://nuget.example.org"),
    };

    private readonly IPackageDownloader _packageDownloader;
    private readonly IPackageStorage _packageStorage;
    private readonly INupkgSource _nupkgSource;

    public NupkgSourceTests(ITestOutputHelper output)
        : base(output)
    {
        this._packageStorage = GetSubstitute<IPackageStorage>();
        this._packageDownloader = GetSubstitute<IPackageDownloader>();

        this._nupkgSource = new NupkgSource(
            Options.Create(Config),
            this._packageStorage,
            this._packageDownloader,
            this.GetTypedLogger<NupkgSource>()
        );
    }

    [Fact]
    public async Task GetFromUpstreamAsync_ReturnsNull_WhenPathDoesNotEndInNupkgAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        PackageResult? result = await this._nupkgSource.GetFromUpstreamAsync(
            path: "/v3/index.json",
            userAgent: null,
            cancellationToken: cancellationToken
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_ReturnsCachedData_WhenFileIsCachedAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        byte[] data = [1, 2, 3, 4];
        string cachedFilePath = Path.Combine(this.TempFolder, "cached.nupkg");

        await File.WriteAllBytesAsync(cachedFilePath, data, cancellationToken);

        this._packageStorage.ReadFileAsync(
                sourcePath: Arg.Any<string>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(cachedFilePath);

        await using PackageResult? result = await this._nupkgSource.GetFromUpstreamAsync(
            path: "/packages/test/1.0.0/test.1.0.0.nupkg",
            userAgent: null,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);
        Assert.Equal(expected: cachedFilePath, actual: result.CachedFilePath);
        Assert.Equal(expected: data.Length, actual: result.ContentLength);
    }

    [Fact]
    public async Task GetFromUpstreamAsync_DownloadsAndCaches_WhenFileIsNotCachedAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        byte[] downloadedData = [5, 6, 7, 8];

        this._packageStorage.ReadFileAsync(
                sourcePath: Arg.Any<string>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns((string?)null);

        using HttpResponseMessage httpResponse = new(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(downloadedData),
        };
        UpstreamPackageResponse upstream = await UpstreamPackageResponse.CreateAsync(httpResponse, cancellationToken);

        this._packageDownloader.ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(upstream);

        this._packageStorage.SaveFileAsync(
                sourcePath: Arg.Any<string>(),
                content: Arg.Any<Stream>(),
                contentLength: Arg.Any<long?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(callInfo => callInfo.ArgAt<Stream>(1));

        await using PackageResult? result = await this._nupkgSource.GetFromUpstreamAsync(
            path: "/packages/test/1.0.0/test.1.0.0.nupkg",
            userAgent: null,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);
        Assert.Equal(expected: downloadedData.Length, actual: result.ContentLength);

        Stream? upstreamStream = result.UpstreamStream;
        Assert.NotNull(upstreamStream);

        await using MemoryStream buffer = new();
        await upstreamStream.CopyToAsync(buffer, cancellationToken);
        Assert.Equal(expected: downloadedData, actual: buffer.ToArray());

        await using Stream verifyStream = await this
            ._packageStorage.Received(1)
            .SaveFileAsync(
                sourcePath: Arg.Any<string>(),
                content: Arg.Any<Stream>(),
                contentLength: Arg.Any<long?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task GetFromUpstreamAsync_DisposesUpstreamStreamExactlyOnce_WhenCachingFailsAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        byte[] downloadedData = [9, 10, 11, 12];

        this._packageStorage.ReadFileAsync(
                sourcePath: Arg.Any<string>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns((string?)null);

        DisposeCountingStream contentStream = new(new MemoryStream(downloadedData));
        SpyHttpContent content = new(stream: contentStream);
        content.Headers.ContentLength = downloadedData.Length;

        using HttpResponseMessage httpResponse = new(HttpStatusCode.OK) { Content = content };
        UpstreamPackageResponse upstream = await UpstreamPackageResponse.CreateAsync(httpResponse, cancellationToken);

        this._packageDownloader.ReadUpstreamAsync(
                requestUri: Arg.Any<Uri>(),
                userAgent: Arg.Any<ProductInfoHeaderValue?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(upstream);

        // Simulates a cache-write failure: the storage layer hands back the same content stream, unwrapped.
        this._packageStorage.SaveFileAsync(
                sourcePath: Arg.Any<string>(),
                content: Arg.Any<Stream>(),
                contentLength: Arg.Any<long?>(),
                cancellationToken: Arg.Any<CancellationToken>()
            )
            .Returns(callInfo => callInfo.ArgAt<Stream>(1));

        PackageResult? result = await this._nupkgSource.GetFromUpstreamAsync(
            path: "/packages/test/1.0.0/test.1.0.0.nupkg",
            userAgent: null,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);

        await result.DisposeAsync();

        Assert.Equal(expected: 1, actual: contentStream.DisposeAsyncCount);
    }
}
