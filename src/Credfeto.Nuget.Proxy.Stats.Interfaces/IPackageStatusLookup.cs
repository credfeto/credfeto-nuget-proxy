using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Credfeto.Nuget.Proxy.Models.Models;

namespace Credfeto.Nuget.Proxy.Stats.Interfaces;

public interface IPackageStatusLookup
{
    ValueTask<IReadOnlyDictionary<string, PackageVersionStatus>> LookupAsync(
        string packageId,
        IReadOnlyList<string> versions,
        CancellationToken cancellationToken
    );
}
