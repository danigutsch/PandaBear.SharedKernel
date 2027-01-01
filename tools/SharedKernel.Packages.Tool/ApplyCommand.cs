using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Packages.Tool;

/// <summary>
/// Implements <c>apply</c>: lists the setup steps and package changes with their privilege, and applies them only with
/// <c>--execute</c>, elevated ones only with <c>--allow-elevation</c>. Afterwards it reads everything again.
/// </summary>
internal static class ApplyCommand
{
    /// <summary>Builds the <c>apply</c> command.</summary>
    public static Command Create(string workingDirectory, PackageHost host)
    {
        var rootOption = new RootOption(workingDirectory);
        var executeOption = new Option<bool>("--execute")
        {
            Description = "Installs the listed changes. Without it nothing is installed.",
        };
        var elevationOption = new Option<bool>("--allow-elevation")
        {
            Description = "Allows the changes that run through sudo (apt, snap, Flatpak, their sources, and Nix). Without it they are refused.",
        };
        var command = new Command("apply", "List what bringing this host to the declaration would change, and change it only with --execute.")
        {
            rootOption,
            executeOption,
            elevationOption,
        };
        command.SetAction(async (parseResult, ct) => await PackagesCommandLine.Execute(
            parseResult,
            async (output, error) => await Run(
                PackagesCommandLine.Root(rootOption, parseResult),
                parseResult.GetValue(executeOption),
                parseResult.GetValue(elevationOption),
                host,
                output,
                error,
                ct).ConfigureAwait(false)).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(
        string root, bool execute, bool allowElevation, PackageHost host, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var configuration = await PackagesConfiguration.Read(root, ct).ConfigureAwait(false);
        var setup = host.Setup(configuration, root);
        return execute
            ? await Execute(setup, allowElevation, output, error, ct).ConfigureAwait(false)
            : await Preview(setup, output, error, ct).ConfigureAwait(false);
    }

    private static async Task<int> Preview(PackageSetup setup, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var plan = await setup.Plan(ct).ConfigureAwait(false);
        await PackageReportWriter.WritePending(plan, static (id, action, privilege) => $"{id}: {action} ({Describe(privilege)})", output, ct).ConfigureAwait(false);
        await PackageReportWriter.WriteProblems(plan, error, ct).ConfigureAwait(false);
        if (plan.PendingCount > 0)
        {
            await output.WriteLineAsync("Preview only. Pass --execute to install.".AsMemory(), ct).ConfigureAwait(false);
        }

        if (!plan.IsComplete)
        {
            return PackageExitCodes.Failure;
        }

        if (plan.PendingCount > 0)
        {
            return PackageExitCodes.Differences;
        }

        await PackageReportWriter.WriteInstalled(plan, output, ct).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> Execute(
        PackageSetup setup, bool allowElevation, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var report = await setup.Apply(allowElevation, ct).ConfigureAwait(false);
        await PackageReportWriter.WriteAttempts(report, output, ct).ConfigureAwait(false);
        await PackageReportWriter.WritePending(report.Remaining, static (id, action, _) => $"{id}: still needed: {action}", output, ct).ConfigureAwait(false);
        await PackageReportWriter.WriteProblems(report.Remaining, error, ct).ConfigureAwait(false);
        if (!report.IsComplete)
        {
            return PackageExitCodes.Failure;
        }

        await PackageReportWriter.WriteInstalled(report.Remaining, output, ct).ConfigureAwait(false);
        return 0;
    }

    private static string Describe(PackageChangePrivilege privilege) => privilege switch
    {
        PackageChangePrivilege.Elevated => "elevated",
        PackageChangePrivilege.Unprivileged => "unprivileged",
        _ => "unsupported",
    };
}
