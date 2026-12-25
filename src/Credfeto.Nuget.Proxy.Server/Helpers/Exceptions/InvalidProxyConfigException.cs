using System;

namespace Credfeto.Nuget.Proxy.Server.Helpers.Exceptions;

public sealed class InvalidProxyConfigException : Exception
{
    public InvalidProxyConfigException() { }

    public InvalidProxyConfigException(string message)
        : base(message) { }

    public InvalidProxyConfigException(string message, Exception innerException)
        : base(message: message, innerException: innerException) { }
}
