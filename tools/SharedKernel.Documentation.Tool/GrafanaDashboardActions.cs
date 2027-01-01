using System.CommandLine;
using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Documentation.Tool;

/// <summary>Runs the <c>grafana check</c> and <c>grafana verify</c> commands and returns their exit codes.</summary>
internal static class GrafanaDashboardActions
{
    private const int SuccessExitCode = 0;
    private const int FailureExitCode = 1;
    private const int UsageExitCode = 2;

    /// <summary>Checks the static contract of the dashboard files in <paramref name="folders"/> and returns the exit code.</summary>
    public static int Check(ParseResult parseResult, string rootPath, string[] folders)
    {
        var output = parseResult.InvocationConfiguration.Output;
        var error = parseResult.InvocationConfiguration.Error;
        var violations = new List<string>();
        var count = 0;
        try
        {
            foreach (var file in EnumerateFiles(rootPath, folders))
            {
                count++;
                violations.AddRange(GrafanaDashboardContract.Check(Path.GetFileNameWithoutExtension(file), BoundedReader.ReadAllText(file, BoundedReader.TextFileLimit)));
            }
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or ArgumentException)
        {
            error.WriteLine($"Dashboard check failed: {exception.Message}");
            return FailureExitCode;
        }

        if (count == 0)
        {
            error.WriteLine("No dashboard files were found.");
            return UsageExitCode;
        }

        if (violations.Count == 0)
        {
            output.WriteLine($"{count} dashboard(s) follow the contract.");
            return SuccessExitCode;
        }

        error.WriteLine("Dashboard contract violations:");
        foreach (var violation in violations)
        {
            error.WriteLine($"- {violation}");
        }

        return FailureExitCode;
    }

    /// <summary>Runs the panel queries of the provisioned dashboards of the Grafana at <paramref name="url"/> and returns the exit code.</summary>
    public static async Task<int> Verify(
        ParseResult parseResult, string rootPath, string url, string? uid, string[] folders, CancellationToken ct)
    {
        var output = parseResult.InvocationConfiguration.Output;
        var error = parseResult.InvocationConfiguration.Error;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var grafana) || grafana.Scheme is not ("http" or "https"))
        {
            await error.WriteLineAsync("--url must be an absolute http or https address.".AsMemory(), ct).ConfigureAwait(false);
            return UsageExitCode;
        }

        var checkedIn = new Dictionary<string, JsonDocument>(StringComparer.Ordinal);
        try
        {
            foreach (var file in EnumerateFiles(rootPath, folders))
            {
                var document = JsonDocument.Parse(await BoundedReader.ReadAllText(file, BoundedReader.TextFileLimit, ct).ConfigureAwait(false));
                checkedIn[document.RootElement.GetProperty("uid").GetString()!] = document;
            }

            using var http = GrafanaQueryVerifier.CreateClient(
                grafana, Environment.GetEnvironmentVariable("GRAFANA_USER"), Environment.GetEnvironmentVariable("GRAFANA_PASSWORD"));
            var verifier = new GrafanaQueryVerifier(http, grafana, TimeProvider.System.GetUtcNow().ToUnixTimeSeconds(), output, error);
            var failures = await verifier.Verify(uid, checkedIn, ct).ConfigureAwait(false);
            return failures.Count == 0 ? SuccessExitCode : FailureExitCode;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or KeyNotFoundException or TaskCanceledException)
        {
            await error.WriteLineAsync($"Dashboard verification failed: {exception.Message}".AsMemory(), ct).ConfigureAwait(false);
            return FailureExitCode;
        }
        finally
        {
            foreach (var document in checkedIn.Values)
            {
                document.Dispose();
            }
        }
    }

    private static IEnumerable<string> EnumerateFiles(string rootPath, string[] folders) =>
        folders.SelectMany(folder => Directory.EnumerateFiles(Path.GetFullPath(folder, rootPath), "*.json").Order(StringComparer.Ordinal));
}
