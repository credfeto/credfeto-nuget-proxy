using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Models.Models;
using Credfeto.Nuget.Proxy.Package.Storage.Interfaces;
using FunFair.Test.Common;
using Microsoft.Extensions.Options;
using Xunit;

namespace Credfeto.Nuget.Proxy.Package.Storage.FileSystem.Tests;

public sealed class FileSystemJsonStorageTests : LoggingFolderCleanupTestBase
{
    private readonly IJsonStorage _jsonStorage;

    public FileSystemJsonStorageTests(ITestOutputHelper output)
        : base(output)
    {
        ProxyServerConfig config = new()
        {
            UpstreamUrls = ["https://upstream.example.org"],
            PublicUrl = new("https://nuget.example.org"),
            Metadata = this.TempFolder,
            JsonMaxAgeSeconds = 60,
        };

        this._jsonStorage = new FileSystemJsonStorage(
            Options.Create(config),
            this.GetTypedLogger<FileSystemJsonStorage>()
        );
    }

    [Fact]
    public async Task LoadAsync_WhenFileDoesNotExist_ReturnsNullAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/index.json");

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task LoadMetadataAsync_WhenFileDoesNotExist_ReturnsNullAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/missing.json");

        JsonMetadata? result = await this._jsonStorage.LoadMetadataAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task SaveAndLoadRoundtripAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/roundtrip.json");

        const string JSON_CONTENT = """{"version":"3.0.0"}""";
        JsonMetadata metadata = new(
            Etag: "\"abc123\"",
            ContentLength: JSON_CONTENT.Length,
            ContentType: "application/json"
        );

        await this._jsonStorage.SaveAsync(
            requestUri: requestUri,
            metadata: metadata,
            jsonContent: JSON_CONTENT,
            cancellationToken: cancellationToken
        );

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);
        Assert.Equal(expected: JSON_CONTENT, actual: result.Value.content);
        Assert.Equal(expected: "\"abc123\"", actual: result.Value.metadata.Etag);
    }

    [Fact]
    public async Task SaveAndLoadRoundtripAsync_WhenFilenameContainsDoubleDotSubstring()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/foo..bar.json");

        const string JSON_CONTENT = """{"version":"3.0.0"}""";
        JsonMetadata metadata = new(
            Etag: "\"abc123\"",
            ContentLength: JSON_CONTENT.Length,
            ContentType: "application/json"
        );

        await this._jsonStorage.SaveAsync(
            requestUri: requestUri,
            metadata: metadata,
            jsonContent: JSON_CONTENT,
            cancellationToken: cancellationToken
        );

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);
        Assert.Equal(expected: JSON_CONTENT, actual: result.Value.content);
    }

    [Fact]
    public async Task SaveAndLoadMetadataRoundtripAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/meta-roundtrip.json");

        const string JSON_CONTENT = """{"version":"3.0.0"}""";
        JsonMetadata metadata = new(
            Etag: "\"meta-etag\"",
            ContentLength: JSON_CONTENT.Length,
            ContentType: "application/json"
        );

        await this._jsonStorage.SaveAsync(
            requestUri: requestUri,
            metadata: metadata,
            jsonContent: JSON_CONTENT,
            cancellationToken: cancellationToken
        );

        JsonMetadata? result = await this._jsonStorage.LoadMetadataAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);
        Assert.Equal(expected: "\"meta-etag\"", actual: result.Value.Etag);
        Assert.Equal(expected: JSON_CONTENT.Length, actual: result.Value.ContentLength);
        Assert.Equal(expected: "application/json", actual: result.Value.ContentType);
    }

    [Fact]
    public async Task LoadAsync_WhenFileIsCorrupt_ReturnsNullAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/corrupted.json");

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org/v3");
        _ = Directory.CreateDirectory(dir);
        string filePath = Path.Combine(path1: dir, path2: "corrupted.json");

        await File.WriteAllTextAsync(
            path: filePath,
            contents: "this is not valid binary format",
            cancellationToken: cancellationToken
        );

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task LoadMetadataAsync_WhenFileIsCorrupt_ReturnsNullAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/corrupted-meta.json");

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org/v3");
        _ = Directory.CreateDirectory(dir);
        string filePath = Path.Combine(path1: dir, path2: "corrupted-meta.json");

        await File.WriteAllTextAsync(
            path: filePath,
            contents: "this is not valid binary format",
            cancellationToken: cancellationToken
        );

        JsonMetadata? result = await this._jsonStorage.LoadMetadataAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task LoadAsync_WhenFileHasOldJsonFormat_ReturnsNullAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/oldfmt.json");

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org/v3");
        _ = Directory.CreateDirectory(dir);
        string filePath = Path.Combine(path1: dir, path2: "oldfmt.json");

        await File.WriteAllTextAsync(
            path: filePath,
            contents: """{"etag":"\"e\"","size":3,"contentType":"application/json","content":"abc"}""",
            cancellationToken: cancellationToken
        );

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.Null(result);
    }

    [Fact]
    public async Task LoadAsync_WhenContentIsWhitespace_ReturnsNullAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/whitespace.json");

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org/v3");
        _ = Directory.CreateDirectory(dir);
        string filePath = Path.Combine(path1: dir, path2: "whitespace.json");

        await WriteBinaryFormatFileAsync(
            filePath: filePath,
            etag: "etag",
            size: 3,
            contentType: "application/json",
            content: "   ",
            cancellationToken: cancellationToken
        );

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.Null(result);
    }

    [Fact]
    public void ConstructorCreatesNonExistentDirectory()
    {
        string newMetaDir = Path.Combine(path1: this.TempFolder, path2: "newmeta");

        Assert.False(
            condition: Directory.Exists(newMetaDir),
            userMessage: "Expected meta directory to not exist before construction"
        );

        ProxyServerConfig config = new()
        {
            UpstreamUrls = ["https://upstream.example.org"],
            PublicUrl = new("https://nuget.example.org"),
            Metadata = newMetaDir,
            JsonMaxAgeSeconds = 60,
        };

        _ = new FileSystemJsonStorage(Options.Create(config), this.GetTypedLogger<FileSystemJsonStorage>());

        Assert.True(
            condition: Directory.Exists(newMetaDir),
            userMessage: "Expected meta directory to be created by constructor"
        );
    }

    [Fact]
    public async Task LoadAsync_WhenFileIsUnreadable_ReturnsNullAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/unreadable.json");

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org/v3");
        _ = Directory.CreateDirectory(dir);
        string filePath = Path.Combine(path1: dir, path2: "unreadable.json");

        await File.WriteAllTextAsync(path: filePath, contents: "content", cancellationToken: cancellationToken);
        File.SetUnixFileMode(path: filePath, mode: UnixFileMode.None);

        try
        {
            (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
                requestUri: requestUri,
                cancellationToken: cancellationToken
            );

            Assert.Null(result);
        }
        finally
        {
            File.SetUnixFileMode(path: filePath, mode: UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task LoadMetadataAsync_WhenFileIsUnreadable_ReturnsNullAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/unreadable-meta.json");

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org/v3");
        _ = Directory.CreateDirectory(dir);
        string filePath = Path.Combine(path1: dir, path2: "unreadable-meta.json");

        await File.WriteAllTextAsync(path: filePath, contents: "content", cancellationToken: cancellationToken);
        File.SetUnixFileMode(path: filePath, mode: UnixFileMode.None);

        try
        {
            JsonMetadata? result = await this._jsonStorage.LoadMetadataAsync(
                requestUri: requestUri,
                cancellationToken: cancellationToken
            );

            Assert.Null(result);
        }
        finally
        {
            File.SetUnixFileMode(path: filePath, mode: UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task LoadAsync_WhenCorruptFileCannotBeDeleted_ReturnsNullAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/nodelete.json");

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org/v3");
        _ = Directory.CreateDirectory(dir);
        string filePath = Path.Combine(path1: dir, path2: "nodelete.json");

        await File.WriteAllTextAsync(
            path: filePath,
            contents: "not valid binary format",
            cancellationToken: cancellationToken
        );
        File.SetUnixFileMode(path: dir, mode: UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
                requestUri: requestUri,
                cancellationToken: cancellationToken
            );

            Assert.Null(result);
        }
        finally
        {
            File.SetUnixFileMode(
                path: dir,
                mode: UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            );
        }
    }

    [Fact]
    public async Task SaveAsync_WhenDirectoryIsReadOnly_LogsErrorAndReturnsAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        CancellationToken cancellationToken = this.CancellationToken();

        string dir = Path.Combine(path1: this.TempFolder, path2: "api.nuget.org", path3: "v3");
        _ = Directory.CreateDirectory(dir);
        File.SetUnixFileMode(path: dir, mode: UnixFileMode.UserRead | UnixFileMode.UserExecute);

        try
        {
            Uri requestUri = new("https://api.nuget.org/v3/readonly.json");
            const string JSON_CONTENT = """{"version":"3.0.0"}""";
            JsonMetadata metadata = new(
                Etag: "\"etag\"",
                ContentLength: JSON_CONTENT.Length,
                ContentType: "application/json"
            );

            await this._jsonStorage.SaveAsync(
                requestUri: requestUri,
                metadata: metadata,
                jsonContent: JSON_CONTENT,
                cancellationToken: cancellationToken
            );
        }
        finally
        {
            File.SetUnixFileMode(
                path: dir,
                mode: UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            );
        }
    }

    [Fact]
    public void EnsureDirectoryExists_WhenMetadataPathIsFile_LogsError()
    {
        string conflictPath = Path.Combine(path1: this.TempFolder, path2: "conflict-meta");
        File.WriteAllText(path: conflictPath, contents: "not a directory");

        ProxyServerConfig config = new()
        {
            UpstreamUrls = ["https://upstream.example.org"],
            PublicUrl = new("https://nuget.example.org"),
            Metadata = conflictPath,
            JsonMaxAgeSeconds = 60,
        };

        _ = new FileSystemJsonStorage(Options.Create(config), this.GetTypedLogger<FileSystemJsonStorage>());
    }

    [Fact]
    public async Task ConcurrentSaveAsync_FileContainsOneOfTheWrittenValuesAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/concurrent.json");

        const string JSON_CONTENT_1 = """{"version":"1.0.0"}""";
        const string JSON_CONTENT_2 = """{"version":"2.0.0"}""";

        JsonMetadata metadata1 = new(
            Etag: "\"etag1\"",
            ContentLength: JSON_CONTENT_1.Length,
            ContentType: "application/json"
        );
        JsonMetadata metadata2 = new(
            Etag: "\"etag2\"",
            ContentLength: JSON_CONTENT_2.Length,
            ContentType: "application/json"
        );

        await Task.WhenAll(
            this._jsonStorage.SaveAsync(
                    requestUri: requestUri,
                    metadata: metadata1,
                    jsonContent: JSON_CONTENT_1,
                    cancellationToken: cancellationToken
                )
                .AsTask(),
            this._jsonStorage.SaveAsync(
                    requestUri: requestUri,
                    metadata: metadata2,
                    jsonContent: JSON_CONTENT_2,
                    cancellationToken: cancellationToken
                )
                .AsTask()
        );

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);
        Assert.True(
            condition: StringComparer.Ordinal.Equals(x: result.Value.content, y: JSON_CONTENT_1)
                || StringComparer.Ordinal.Equals(x: result.Value.content, y: JSON_CONTENT_2),
            userMessage: "Concurrent writes must not produce a corrupt mix of both payloads"
        );
    }

    [Fact]
    public async Task SaveAsync_WhenCancelledBeforeWrite_ExistingFileIsPreservedAsync()
    {
        CancellationToken cancellationToken = this.CancellationToken();
        Uri requestUri = new("https://api.nuget.org/v3/preserve.json");

        const string ORIGINAL_CONTENT = """{"version":"1.0.0"}""";
        JsonMetadata originalMetadata = new(
            Etag: "\"original\"",
            ContentLength: ORIGINAL_CONTENT.Length,
            ContentType: "application/json"
        );

        await this._jsonStorage.SaveAsync(
            requestUri: requestUri,
            metadata: originalMetadata,
            jsonContent: ORIGINAL_CONTENT,
            cancellationToken: cancellationToken
        );

        using CancellationTokenSource cts = new();
        await cts.CancelAsync();

        const string NEW_CONTENT = """{"version":"2.0.0"}""";
        JsonMetadata newMetadata = new(
            Etag: "\"new\"",
            ContentLength: NEW_CONTENT.Length,
            ContentType: "application/json"
        );

        await this._jsonStorage.SaveAsync(
            requestUri: requestUri,
            metadata: newMetadata,
            jsonContent: NEW_CONTENT,
            cancellationToken: cts.Token
        );

        (JsonMetadata metadata, string content)? result = await this._jsonStorage.LoadAsync(
            requestUri: requestUri,
            cancellationToken: cancellationToken
        );

        Assert.NotNull(result);
        Assert.Equal(expected: ORIGINAL_CONTENT, actual: result.Value.content);
    }

    private static async ValueTask WriteBinaryFormatFileAsync(
        string filePath,
        string etag,
        long size,
        string contentType,
        string content,
        CancellationToken cancellationToken
    )
    {
        byte[] magic = [(byte)'N', (byte)'G', (byte)'J', (byte)'B'];
        const byte version = 1;

        string metaJson = $$$"""{"etag":"{{{etag}}}","size":{{{size}}},"contentType":"{{{contentType}}}"}""";
        byte[] metaBytes = Encoding.UTF8.GetBytes(metaJson);

        await using FileStream stream = File.Create(filePath);
        await stream.WriteAsync(buffer: magic, cancellationToken: cancellationToken);
        stream.WriteByte(version);

        byte[] lengthBuffer = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(destination: lengthBuffer, value: (uint)metaBytes.Length);
        await stream.WriteAsync(buffer: lengthBuffer, cancellationToken: cancellationToken);

        await stream.WriteAsync(buffer: metaBytes, cancellationToken: cancellationToken);

        await using BrotliStream brotli = new(stream: stream, compressionLevel: CompressionLevel.Optimal);
        await using StreamWriter writer = new(stream: brotli, encoding: Encoding.UTF8, leaveOpen: true);
        await writer.WriteAsync(content.AsMemory(), cancellationToken);
    }
}
