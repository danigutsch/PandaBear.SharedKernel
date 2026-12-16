using System.Text.Json;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Pins the fixtures' SDK to the one this repository builds with, which every environment that runs the tests has installed.</summary>
internal static class NuGetTrialSdk
{
    /// <summary>Gets the <c>global.json</c> text that requests exactly the repository's SDK.</summary>
    internal static string GlobalJson { get; } = Create();

    private static string Create()
    {
        var path = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "global.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var version = document.RootElement.GetProperty("sdk").GetProperty("version").GetString()
            ?? throw new InvalidOperationException("The repository global.json names no SDK version.");
        return JsonSerializer.Serialize(new { sdk = new { version, rollForward = "disable" } });
    }
}
