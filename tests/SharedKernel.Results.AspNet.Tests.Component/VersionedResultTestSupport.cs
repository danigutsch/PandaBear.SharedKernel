using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Results.AspNet.Tests.Component;

/// <summary>A versioned record and a context that executes its responses.</summary>
internal static class VersionedResultTestSupport
{
    /// <summary>A record with a version.</summary>
    /// <param name="Name">The name.</param>
    /// <param name="Version">The version.</param>
    internal sealed record Row(string Name, long Version);

    /// <summary>Creates a context that can execute results and capture their body.</summary>
    /// <returns>The context.</returns>
    internal static DefaultHttpContext NewContext() => new()
    {
        RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
        Response =
        {
            Body = new MemoryStream(),
        },
    };
}
