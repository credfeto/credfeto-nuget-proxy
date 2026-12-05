using System;

namespace Credfeto.Nuget.Proxy.Server.Helpers.Exceptions;

public sealed class InvalidLogLevelException : Exception
{
    public InvalidLogLevelException() { }

    public InvalidLogLevelException(string message)
        : base(message) { }

    public InvalidLogLevelException(string message, Exception innerException)
        : base(message: message, innerException: innerException) { }
}
