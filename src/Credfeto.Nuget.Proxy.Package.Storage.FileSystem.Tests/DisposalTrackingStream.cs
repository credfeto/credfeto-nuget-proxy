using System.IO;
using System.Threading.Tasks;

namespace Credfeto.Nuget.Proxy.Package.Storage.FileSystem.Tests;

internal sealed class DisposalTrackingStream : MemoryStream
{
    public DisposalTrackingStream(byte[] content)
        : base(content) { }

    public int DisposeCount { get; private set; }

    public int AsyncDisposeCount { get; private set; }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ++this.DisposeCount;
        }

        base.Dispose(disposing);
    }

    public override ValueTask DisposeAsync()
    {
        ++this.AsyncDisposeCount;

        return base.DisposeAsync();
    }
}
