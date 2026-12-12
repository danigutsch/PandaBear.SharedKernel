using Microsoft.Extensions.Hosting;

namespace SharedKernel.OpenApi;

/// <summary>
/// Identifies the ASP.NET Core build-time OpenAPI document generator process.
/// </summary>
public static class OpenApiGenerationMode
{
    /// <summary>
    /// The environment name reserved for build-time OpenAPI generation.
    /// </summary>
    public const string HostEnvironmentName = OpenApiGenerationProcess.EnvironmentName;

    /// <summary>
    /// Determines whether the current process is the trusted build-time OpenAPI document generator.
    /// </summary>
    /// <param name="environment">The host environment.</param>
    /// <returns><see langword="true" /> only for an explicitly marked document generator process; otherwise, <see langword="false" />.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="environment"/> is <see langword="null"/>.</exception>
    public static bool IsEnabled(IHostEnvironment environment) => OpenApiGenerationProcess.IsRunning(environment);

    /// <summary>Determines generation mode from an explicit entry assembly name, so tests need not depend on the real entry assembly.</summary>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="environment"/> is <see langword="null"/>.</exception>
    internal static bool IsEnabled(IHostEnvironment environment, string? entryAssemblyName) =>
        OpenApiGenerationProcess.IsRunning(environment, entryAssemblyName);
}
