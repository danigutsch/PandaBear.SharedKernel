using System.Reflection;
using Microsoft.Extensions.Hosting;
using SharedKernel.OpenApi;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>Decides whether a hosted relay or consumer runs its background delivery in the current process.</summary>
internal static class IntegrationEventBackgroundDelivery
{
    /// <summary>Returns whether background delivery runs: never in the build-time OpenAPI document generator process.</summary>
    /// <param name="environment">The host environment, or <see langword="null" /> for a container without a host.</param>
    public static bool IsAllowed(IHostEnvironment? environment) =>
        IsAllowed(environment, Assembly.GetEntryAssembly()?.GetName().Name);

    /// <summary>Returns whether background delivery runs for an explicit entry assembly name, so tests need not depend on the real entry assembly.</summary>
    /// <param name="environment">The host environment, or <see langword="null" /> for a container without a host.</param>
    /// <param name="entryAssemblyName">The name of the process entry assembly.</param>
    internal static bool IsAllowed(IHostEnvironment? environment, string? entryAssemblyName) =>
        environment is null || !OpenApiGenerationProcess.IsRunning(environment, entryAssemblyName);
}
