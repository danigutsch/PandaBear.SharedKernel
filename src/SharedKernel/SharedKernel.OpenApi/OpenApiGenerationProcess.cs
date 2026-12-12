using System.Reflection;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.OpenApi;

/// <summary>
/// Recognizes the ASP.NET Core build-time OpenAPI document generator process. The type depends only on the hosting
/// abstractions, so a package without ASP.NET Core links this file to recognize the process the same way.
/// </summary>
internal static class OpenApiGenerationProcess
{
    /// <summary>The environment name reserved for build-time OpenAPI generation.</summary>
    internal const string EnvironmentName = "OpenApiGeneration";

    private const string DocumentGeneratorAssemblyName = "GetDocument.Insider";

    /// <summary>Determines whether the current process is the trusted build-time OpenAPI document generator.</summary>
    /// <param name="environment">The host environment.</param>
    /// <returns><see langword="true" /> only for an explicitly marked document generator process.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="environment" /> is <see langword="null" />.</exception>
    internal static bool IsRunning(IHostEnvironment environment) =>
        IsRunning(environment, Assembly.GetEntryAssembly()?.GetName().Name);

    /// <summary>Determines generation mode from an explicit entry assembly name, so tests need not depend on the real entry assembly.</summary>
    /// <param name="environment">The host environment.</param>
    /// <param name="entryAssemblyName">The name of the process entry assembly, or <see langword="null" /> when unknown.</param>
    /// <returns><see langword="true" /> only for the generation environment inside the document generator assembly.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="environment" /> is <see langword="null" />.</exception>
    internal static bool IsRunning(IHostEnvironment environment, string? entryAssemblyName)
    {
        ArgumentNullException.ThrowIfNull(environment);

        return environment.IsEnvironment(EnvironmentName)
               && string.Equals(entryAssemblyName, DocumentGeneratorAssemblyName, StringComparison.Ordinal);
    }
}
