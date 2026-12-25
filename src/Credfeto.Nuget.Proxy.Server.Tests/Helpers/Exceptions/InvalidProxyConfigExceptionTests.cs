using System;
using Credfeto.Nuget.Proxy.Server.Helpers.Exceptions;
using FunFair.Test.Common;
using Xunit;

namespace Credfeto.Nuget.Proxy.Server.Tests.Helpers.Exceptions;

public sealed class InvalidProxyConfigExceptionTests : TestBase
{
    [Fact]
    public void ParameterlessConstructorUsesDefaultMessageWithNoInnerException()
    {
        InvalidProxyConfigException exception = new();

        Assert.Contains(
            expectedSubstring: nameof(InvalidProxyConfigException),
            actualString: exception.Message,
            comparisonType: StringComparison.Ordinal
        );
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void MessageConstructorKeepsMessage()
    {
        InvalidProxyConfigException exception = new("Bad setting");

        Assert.Equal(expected: "Bad setting", actual: exception.Message);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void MessageAndInnerExceptionConstructorKeepsBoth()
    {
        InvalidOperationException inner = new("Inner failure");

        InvalidProxyConfigException exception = new(message: "Bad setting", innerException: inner);

        Assert.Equal(expected: "Bad setting", actual: exception.Message);
        Assert.Same(expected: inner, actual: exception.InnerException);
    }
}
