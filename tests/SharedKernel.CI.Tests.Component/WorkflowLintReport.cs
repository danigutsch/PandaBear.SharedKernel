using System.Text.Json;

namespace SharedKernel.CI.Tests.Component;

/// <summary>Reads the evidence file that the workflow lint writes.</summary>
internal static class WorkflowLintReport
{
    /// <summary>Parses the report at <paramref name="path"/> below <paramref name="root"/>.</summary>
    public static async Task<JsonDocument> Read(string root, string path) =>
        JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(root, path), TestContext.Current.CancellationToken));
}
