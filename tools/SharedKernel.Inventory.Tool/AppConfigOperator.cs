using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the desired and the live configuration of an app and reports whether they differ along the declared paths. It reads files only and prints no value.</summary>
internal static class AppConfigOperator
{
    /// <summary>Runs <c>plan</c> (prints the result as JSON and exits 0) or <c>verify</c> (prints a line for each path and exits 1 when anything differs).</summary>
    internal static async Task<int> Run(InvocationConfiguration io, string desiredPath, string currentPath, string? pathsPath, bool verify, CancellationToken ct)
    {
        JsonObject result;
        try
        {
            var desired = PolicyNodes.FromJson(await PolicyInputFile.Read(desiredPath, false, ct).ConfigureAwait(false));
            var current = PolicyNodes.FromJson(await PolicyInputFile.Read(currentPath, false, ct).ConfigureAwait(false));
            var paths = pathsPath is null ? [] : AppConfigComparison.ReadPaths(PolicyNodes.FromJson(await PolicyInputFile.Read(pathsPath, false, ct).ConfigureAwait(false)));
            result = AppConfigComparison.Compare(desired, current, paths);
        }
        catch (Exception exception) when (AccessInputFailure.Handles(exception))
        {
            return await AccessInputFailure.Report(io, "app configuration input", exception, ct).ConfigureAwait(false);
        }

        if (!verify)
        {
            await io.Output.WriteLineAsync(result.ToJsonString().AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        var report = new SmokeReport(io, ct);
        var comparisons = result["comparisons"]!.AsArray();
        foreach (var comparison in comparisons)
        {
            var name = comparison!["pathString"]!.GetValue<string>();
            var reason = comparison["desiredError"]?.GetValue<string>() is { } desiredError ? $"desired: {desiredError}" : comparison["currentError"]?.GetValue<string>() is { } currentError ? $"live: {currentError}" : "values differ";
            await report.Add(comparison["equal"]!.GetValue<bool>() ? SmokeVerdict.Pass($"{name}: equal") : SmokeVerdict.Fail($"{name}: {reason}")).ConfigureAwait(false);
        }

        if (comparisons.Count == 0)
        {
            await report.Add(result["equal"]!.GetValue<bool>() ? SmokeVerdict.Pass("whole documents are equal") : SmokeVerdict.Fail("whole documents differ")).ConfigureAwait(false);
        }

        return report.ExitCode;
    }
}
