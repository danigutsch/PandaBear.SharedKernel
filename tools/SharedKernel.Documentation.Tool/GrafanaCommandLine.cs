using System.CommandLine;
using System.Text.Json;

namespace SharedKernel.Documentation.Tool;

/// <summary>Builds the <c>grafana</c> command group of the <c>docs</c> tool.</summary>
internal static class GrafanaCommandLine
{
    private const int SuccessExitCode = 0;
    private const int FailureExitCode = 1;
    private const int UsageExitCode = 2;


    /// <summary>Creates the <c>grafana</c> command with its <c>check</c> and <c>verify</c> subcommands.</summary>
    public static Command Create(string rootPath)
    {
        var grafana = new Command("grafana", "Checks and verifies Grafana dashboards.");
        grafana.Subcommands.Add(CreateCheckCommand(rootPath));
        grafana.Subcommands.Add(CreateVerifyCommand(rootPath));
        return grafana;
    }

    private static Command CreateCheckCommand(string rootPath)
    {
        var command = new Command("check", "Check the static contract of dashboard files: purpose panel, descriptions, units, queries and unique panel IDs.");
        var folders = new Option<string[]>("--dashboards")
        {
            Description = "A dashboard folder, relative to the current directory. Repeat the option for more folders.",
            HelpName = "path",
            Required = true,
            AllowMultipleArgumentsPerToken = true,
        };
        command.Options.Add(folders);
        command.SetAction(parseResult => Check(parseResult, rootPath, parseResult.GetRequiredValue(folders)));
        return command;
    }

    private static Command CreateVerifyCommand(string rootPath)
    {
        var command = new Command(
            "verify",
            "Run the panel queries of the file-provisioned dashboards of a running Grafana through its datasource proxy. "
            + "Basic credentials come from GRAFANA_USER and GRAFANA_PASSWORD and are sent only over https or to a loopback address.");
        var url = new Option<string>("--url") { Description = "The Grafana base address, http or https.", HelpName = "url", Required = true };
        var uid = new Option<string?>("--dashboard") { Description = "Verify only the dashboard with this UID.", HelpName = "uid" };
        var folders = new Option<string[]>("--dashboards")
        {
            Description = "A checked-in dashboard folder whose panel targets the provisioned dashboards must equal. Repeat for more folders.",
            HelpName = "path",
            AllowMultipleArgumentsPerToken = true,
        };
        command.Options.Add(url);
        command.Options.Add(uid);
        command.Options.Add(folders);
        command.SetAction((parseResult, cancellationToken) => Verify(
            parseResult, rootPath, parseResult.GetRequiredValue(url), parseResult.GetValue(uid), parseResult.GetValue(folders) ?? [], cancellationToken));
        return command;
    }

    private static int Check(ParseResult parseResult, string rootPath, string[] folders)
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
                violations.AddRange(GrafanaDashboardContract.Check(Path.GetFileNameWithoutExtension(file), File.ReadAllText(file)));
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

    private static async Task<int> Verify(
        ParseResult parseResult, string rootPath, string url, string? uid, string[] folders, CancellationToken cancellationToken)
    {
        var output = parseResult.InvocationConfiguration.Output;
        var error = parseResult.InvocationConfiguration.Error;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var grafana) || grafana.Scheme is not ("http" or "https"))
        {
            await error.WriteLineAsync("--url must be an absolute http or https address.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return UsageExitCode;
        }

        var checkedIn = new Dictionary<string, JsonDocument>(StringComparer.Ordinal);
        try
        {
            foreach (var file in EnumerateFiles(rootPath, folders))
            {
                var document = JsonDocument.Parse(await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false));
                checkedIn[document.RootElement.GetProperty("uid").GetString()!] = document;
            }

            using var http = GrafanaQueryVerifier.CreateClient(
                grafana, Environment.GetEnvironmentVariable("GRAFANA_USER"), Environment.GetEnvironmentVariable("GRAFANA_PASSWORD"));
            var verifier = new GrafanaQueryVerifier(http, grafana, TimeProvider.System.GetUtcNow().ToUnixTimeSeconds(), output, error);
            var failures = await verifier.Verify(uid, checkedIn, cancellationToken).ConfigureAwait(false);
            return failures.Count == 0 ? SuccessExitCode : FailureExitCode;
        }
        catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException or HttpRequestException or InvalidOperationException or KeyNotFoundException or TaskCanceledException)
        {
            await error.WriteLineAsync($"Dashboard verification failed: {exception.Message}".AsMemory(), cancellationToken).ConfigureAwait(false);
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
