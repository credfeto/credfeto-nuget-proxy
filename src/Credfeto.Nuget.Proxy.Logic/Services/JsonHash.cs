using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace Credfeto.Nuget.Proxy.Logic.Services;

internal static class JsonHash
{
    public static string Compute(string json)
    {
        return Base64Url.EncodeToString(SHA512.HashData(Encoding.UTF8.GetBytes(json)));
    }
}
