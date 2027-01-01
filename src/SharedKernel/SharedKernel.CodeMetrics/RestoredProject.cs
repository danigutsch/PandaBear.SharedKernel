using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.CodeMetrics;

/// <summary>Reads what the restore of a project recorded.</summary>
internal static class RestoredProject
{
    /// <summary>Gets the target frameworks that a project was restored for.</summary>
    /// <param name="project">The path of the project.</param>
    /// <returns>The frameworks.</returns>
    /// <exception cref="InvalidDataException">The restore recorded no framework or an invalid one.</exception>
    public static string[] Frameworks(string project)
    {
        using var restored = Read(project);
        string?[] frameworks = [.. restored.RootElement.GetProperty("project").GetProperty("restore").GetProperty("originalTargetFrameworks")
            .EnumerateArray().Select(static item => item.GetString())];
        if (frameworks.Length == 0)
        {
            throw new InvalidDataException($"No restored frameworks for '{project}'.");
        }

        if (Array.Exists(frameworks, static framework => string.IsNullOrWhiteSpace(framework) || framework is "." or ".." || framework != Path.GetFileName(framework)))
        {
            throw new InvalidDataException($"Invalid restored framework for '{project}'.");
        }

        return frameworks!;
    }

    /// <summary>Gets whether a build of a project can write the files with the static web assets of a project.</summary>
    /// <param name="project">The path of the project.</param>
    /// <returns>True when the project or a project that it references uses an SDK with static web assets.</returns>
    public static bool UsesStaticWebAssets(string project)
    {
        using var restored = Read(project);
        var directory = Path.GetDirectoryName(project)!;
        return HasStaticWebAssets(project)
            || (restored.RootElement.TryGetProperty("libraries", out var libraries) && libraries.EnumerateObject().Any(library =>
                library.Value.TryGetProperty("msbuildProject", out var path) && HasStaticWebAssets(Path.Combine(directory, path.GetString()!))));
    }

    // The Razor SDK adds static web assets, and the SDKs for web applications and Blazor WebAssembly include it.
    private static bool HasStaticWebAssets(string project) =>
        File.Exists(project) && BoundedReader.ReadAllText(project, BoundedReader.TextFileLimit) is var text
        && (text.Contains("Microsoft.NET.Sdk.Razor", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Microsoft.NET.Sdk.Web", StringComparison.OrdinalIgnoreCase)
            || text.Contains("Microsoft.NET.Sdk.BlazorWebAssembly", StringComparison.OrdinalIgnoreCase));

    private static JsonDocument Read(string project) =>
        JsonDocument.Parse(BoundedReader.ReadAllBytes(
            Path.Combine(Path.GetDirectoryName(project)!, "obj", "project.assets.json"), BoundedReader.ReportFileLimit));
}
