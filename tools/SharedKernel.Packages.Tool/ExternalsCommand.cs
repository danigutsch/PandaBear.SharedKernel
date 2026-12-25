using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;

namespace SharedKernel.Packages.Tool;

/// <summary>
/// Implements <c>externals</c>: lists the pinned release assets that are not installed as declared, and installs them only
/// with <c>--execute</c>. After installing it reads the installed state again.
/// </summary>
internal static class ExternalsCommand
{
    /// <summary>Builds the <c>externals</c> command.</summary>
    /// <param name="workingDirectory">The directory that a relative path and the default root are resolved from.</param>
    /// <param name="host">The programs and the default home directory of this host.</param>
    /// <param name="createClient">Creates the client for the downloads.</param>
    public static Command Create(string workingDirectory, PackageHost host, Func<HttpClient> createClient)
    {
        var rootOption = new RootOption(workingDirectory);
        var homeOption = new HomeOption(workingDirectory, host.HomeDirectory);
        var executeOption = new Option<bool>("--execute")
        {
            Description = "Downloads and installs the listed entries. Without it nothing is downloaded or installed.",
        };
        var command = new Command(
            "externals", "List the pinned release assets in .config/sharedkernel-externals.json that are not installed, and install them only with --execute.")
        {
            rootOption,
            homeOption,
            executeOption,
        };
        command.SetAction(async (parseResult, cancellationToken) => await PackagesCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var home = homeOption.GetExistingDirectory(parseResult);
                using var client = createClient();
                return await Run(
                    root, host.Externals(client, home, root), parseResult.GetValue(executeOption), output, error, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    /// <summary>
    /// Creates the client for the downloads: it follows a limited number of HTTPS redirects, because release hosts redirect
    /// to their storage, keeps no cookies, and leaves the time limit to the installer.
    /// </summary>
    public static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler
        {
            MaxAutomaticRedirections = 5,
            UseCookies = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
        })
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(PackageHttp.UserAgent);
        return client;
    }

    private static async Task<int> Run(
        string root, ExternalAssetInstaller installer, bool execute, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var configuration = await ExternalsConfiguration.Read(root, cancellationToken).ConfigureAwait(false);
        if (configuration.IsFailure)
        {
            await Write(error, configuration.ErrorDetails!.Detail, cancellationToken).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        if (!execute)
        {
            var plan = await installer.Plan(configuration.Value, cancellationToken).ConfigureAwait(false);
            return await Preview(plan, output, error, cancellationToken).ConfigureAwait(false);
        }

        var report = await installer.Apply(configuration.Value, cancellationToken).ConfigureAwait(false);
        foreach (var outcome in report.Outcomes)
        {
            await Write(output, $"{Describe(outcome.Asset)}: {Result(outcome)}", cancellationToken).ConfigureAwait(false);
        }

        return await WriteCheck(report, output, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> Preview(ExternalAssetPlan plan, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (plan.Pending.Count == 0)
        {
            await WriteInstalled(plan, output, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        foreach (var asset in plan.Pending)
        {
            var line = asset.Problem is null ? Describe(asset) : $"{Id(asset)}: {asset.Target}: {asset.Problem}";
            await Write(asset.Problem is null ? output : error, line, cancellationToken).ConfigureAwait(false);
        }

        if (plan.Pending.Any(static asset => asset.Problem is not null))
        {
            return PlanCommand.FailureExitCode;
        }

        await Write(output, "Preview only. Pass --execute to install.", cancellationToken).ConfigureAwait(false);
        return PlanCommand.DifferencesExitCode;
    }

    private static async Task<int> WriteCheck(ExternalAssetReport report, TextWriter output, CancellationToken cancellationToken)
    {
        if (report.IsComplete)
        {
            await WriteInstalled(report.Remaining, output, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        foreach (var asset in report.Remaining.Pending)
        {
            await Write(output, $"{Id(asset)}: still needed: {Action(asset)}", cancellationToken).ConfigureAwait(false);
        }

        return PlanCommand.FailureExitCode;
    }

    private static string Result(ExternalAssetOutcome outcome) => outcome switch
    {
        { Installed: false } => "failed: " + outcome.Detail,
        { Detail: { } note } => "installed; " + note,
        _ => "installed",
    };

    private static string Id(ExternalAsset asset) => asset.Kind == ExternalAssetKind.Archive ? "archive" : "executable";

    private static string Describe(ExternalAsset asset) => $"{Id(asset)}: {Action(asset)}";

    private static string Action(ExternalAsset asset) => $"{(asset.Replaces ? "replace" : "install")} {asset.Target}";

    private static async Task WriteInstalled(ExternalAssetPlan plan, TextWriter output, CancellationToken cancellationToken) =>
        await Write(
            output,
            string.Create(CultureInfo.InvariantCulture, $"All {plan.DeclaredCount} declared external assets are installed."),
            cancellationToken).ConfigureAwait(false);

    private static async Task Write(TextWriter writer, string line, CancellationToken cancellationToken) =>
        await writer.WriteLineAsync(ControlCharacters.Escape(line).AsMemory(), cancellationToken).ConfigureAwait(false);
}
