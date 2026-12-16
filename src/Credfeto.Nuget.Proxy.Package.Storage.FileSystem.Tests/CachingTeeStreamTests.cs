using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Package.Storage.Interfaces;
using FunFair.Test.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Credfeto.Nuget.Proxy.Package.Storage.FileSystem.Tests;

public sealed class CachingTeeStreamTests : LoggingFolderCleanupTestBase
{
    private const string PACKAGE_FOLDER = "pkg";
    private const string PACKAGE_PATH = PACKAGE_FOLDER + "/tee.nupkg";

    private static readonly byte[] Content = [1, 2, 3, 4, 5];

    private readonly IPackageStorage _packageStorage;

    public CachingTeeStreamTests(ITestOutputHelper output)
        : base(output)
    {
        ProxyServerConfig config = new()
        {
            UpstreamUrls = ["https://upstream.example.org"],
            PublicUrl = new("https://nuget.example.org"),
            Packages = this.TempFolder,
            JsonMaxAgeSeconds = 60,
        };

        this._packageStorage = new FileSystemPackageStorage(
            Options.Create(config),
            NullLoggerFactory.Instance,
            this.GetTypedLogger<FileSystemPackageStorage>()
        );
    }

    private string PackageFolder => Path.Combine(path1: this.TempFolder, path2: PACKAGE_FOLDER);

    [Fact]
    public async Task DisposeAsync_AfterCachingCompletes_DisposesSourceAsynchronouslyAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using DisposalTrackingStream source = new(Content);
        Stream tee = await this.SaveAsync(source: source, cancellationToken: cancellationToken);

        await tee.CopyToAsync(Stream.Null, cancellationToken);
        await tee.DisposeAsync();

        Assert.Equal(expected: 1, actual: source.AsyncDisposeCount);
        Assert.Equal(expected: 1, actual: source.DisposeCount);
        Assert.Equal(
            expected: Content,
            actual: await File.ReadAllBytesAsync(
                Path.Combine(path1: this.TempFolder, path2: PACKAGE_PATH),
                cancellationToken
            )
        );
    }

    [Fact]
    public async Task DisposeAsync_WhenCachingIncomplete_DisposesSourceAndDeletesTempFileAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using DisposalTrackingStream source = new(Content);
        Stream tee = await this.SaveAsync(source: source, cancellationToken: cancellationToken);

        await tee.DisposeAsync();

        Assert.Equal(expected: 1, actual: source.AsyncDisposeCount);
        Assert.Equal(expected: 1, actual: source.DisposeCount);
        Assert.Empty(Directory.GetFiles(this.PackageFolder));
    }

    [Fact]
    public async Task Dispose_AfterCachingCompletes_DisposesSourceAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using DisposalTrackingStream source = new(Content);
        Stream tee = await this.SaveAsync(source: source, cancellationToken: cancellationToken);

        await tee.CopyToAsync(Stream.Null, cancellationToken);
        DisposeSynchronously(tee);

        Assert.Equal(expected: 0, actual: source.AsyncDisposeCount);
        Assert.Equal(expected: 1, actual: source.DisposeCount);
        Assert.Equal(
            expected: Content,
            actual: await File.ReadAllBytesAsync(
                Path.Combine(path1: this.TempFolder, path2: PACKAGE_PATH),
                cancellationToken
            )
        );
    }

    [Fact]
    public async Task Dispose_WhenCachingIncomplete_DisposesSourceAndDeletesTempFileAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using DisposalTrackingStream source = new(Content);
        Stream tee = await this.SaveAsync(source: source, cancellationToken: cancellationToken);

        DisposeSynchronously(tee);

        Assert.Equal(expected: 0, actual: source.AsyncDisposeCount);
        Assert.Equal(expected: 1, actual: source.DisposeCount);
        Assert.Empty(Directory.GetFiles(this.PackageFolder));
    }

    [Fact]
    public async Task DisposeAsync_CalledTwice_DisposesSourceOnceAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using DisposalTrackingStream source = new(Content);
        Stream tee = await this.SaveAsync(source: source, cancellationToken: cancellationToken);

        await tee.DisposeAsync();
        await tee.DisposeAsync();

        Assert.Equal(expected: 1, actual: source.AsyncDisposeCount);
        Assert.Equal(expected: 1, actual: source.DisposeCount);
    }

    [Fact]
    public async Task Dispose_CalledTwice_DisposesSourceOnceAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using DisposalTrackingStream source = new(Content);
        Stream tee = await this.SaveAsync(source: source, cancellationToken: cancellationToken);

        DisposeSynchronously(tee);
        DisposeSynchronously(tee);

        Assert.Equal(expected: 1, actual: source.DisposeCount);
        Assert.Empty(Directory.GetFiles(this.PackageFolder));
    }

    [Fact]
    public async Task DisposeAsync_AfterDispose_DisposesSourceOnceAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();

        await using DisposalTrackingStream source = new(Content);
        Stream tee = await this.SaveAsync(source: source, cancellationToken: cancellationToken);

        DisposeSynchronously(tee);
        await tee.DisposeAsync();

        Assert.Equal(expected: 0, actual: source.AsyncDisposeCount);
        Assert.Equal(expected: 1, actual: source.DisposeCount);
    }

    private async ValueTask<Stream> SaveAsync(Stream source, CancellationToken cancellationToken)
    {
        Stream tee = await this._packageStorage.SaveFileAsync(
            sourcePath: PACKAGE_PATH,
            content: source,
            contentLength: Content.Length,
            cancellationToken: cancellationToken
        );

        Assert.NotSame(expected: source, actual: tee);

        return tee;
    }

    private static void DisposeSynchronously(IDisposable disposable)
    {
        disposable.Dispose();
    }
}
