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
    /// <param name="createClient">Creates the client for the downloads; <see cref="PackageHttp.CreateDownloadClient"/> when <see langword="null"/>.</param>
    public static Command Create(string workingDirectory, PackageHost host, Func<HttpClient>? createClient = null)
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
        command.SetAction(async (parseResult, ct) => await PackagesCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var home = homeOption.GetExistingDirectory(parseResult);
                using var client = (createClient ?? PackageHttp.CreateDownloadClient)();
                return await Run(
                    root, host.Externals(client, home, root), parseResult.GetValue(executeOption), output, error, ct).ConfigureAwait(false);
            }).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(
        string root, ExternalAssetInstaller installer, bool execute, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var configuration = await ExternalsConfiguration.Read(root, ct).ConfigureAwait(false);
        if (configuration.IsFailure)
        {
            await Write(error, configuration.ErrorDetails!.Detail, ct).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        if (!execute)
        {
            var plan = await installer.Plan(configuration.Value, ct).ConfigureAwait(false);
            return await Preview(plan, output, error, ct).ConfigureAwait(false);
        }

        var report = await installer.Apply(configuration.Value, ct).ConfigureAwait(false);
        foreach (var outcome in report.Outcomes)
        {
            await Write(output, $"{Describe(outcome.Asset)}: {Result(outcome)}", ct).ConfigureAwait(false);
        }

        return await WriteCheck(report, output, ct).ConfigureAwait(false);
    }

    private static async Task<int> Preview(ExternalAssetPlan plan, TextWriter output, TextWriter error, CancellationToken ct)
    {
        if (plan.Pending.Count == 0)
        {
            await WriteInstalled(plan, output, ct).ConfigureAwait(false);
            return 0;
        }

        foreach (var asset in plan.Pending)
        {
            var line = asset.Problem is null ? Describe(asset) : $"{Id(asset)}: {asset.Target}: {asset.Problem}";
            await Write(asset.Problem is null ? output : error, line, ct).ConfigureAwait(false);
        }

        if (plan.Pending.Any(static asset => asset.Problem is not null))
        {
            return PlanCommand.FailureExitCode;
        }

        await Write(output, "Preview only. Pass --execute to install.", ct).ConfigureAwait(false);
        return PlanCommand.DifferencesExitCode;
    }

    private static async Task<int> WriteCheck(ExternalAssetReport report, TextWriter output, CancellationToken ct)
    {
        if (report.IsComplete)
        {
            await WriteInstalled(report.Remaining, output, ct).ConfigureAwait(false);
            return 0;
        }

        foreach (var asset in report.Remaining.Pending)
        {
            await Write(output, $"{Id(asset)}: still needed: {Action(asset)}", ct).ConfigureAwait(false);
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

    private static async Task WriteInstalled(ExternalAssetPlan plan, TextWriter output, CancellationToken ct) =>
        await Write(
            output,
            string.Create(CultureInfo.InvariantCulture, $"All {plan.DeclaredCount} declared external assets are installed."),
            ct).ConfigureAwait(false);

    private static async Task Write(TextWriter writer, string line, CancellationToken ct) =>
        await writer.WriteLineAsync(ControlCharacters.Escape(line).AsMemory(), ct).ConfigureAwait(false);
}
