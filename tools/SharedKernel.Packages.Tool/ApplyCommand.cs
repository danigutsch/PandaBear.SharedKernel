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
            Description = "Allows the changes that run through sudo (apt, snap, Flatpak, and their sources). Without it they are refused.",
        };
        var command = new Command("apply", "List what bringing this host to the declaration would change, and change it only with --execute.")
        {
            rootOption,
            executeOption,
            elevationOption,
        };
        command.SetAction(async (parseResult, cancellationToken) => await PackagesCommandLine.Execute(
            parseResult,
            async (output, error) => await Run(
                rootOption.GetExistingDirectory(parseResult),
                parseResult.GetValue(executeOption),
                parseResult.GetValue(elevationOption),
                host,
                output,
                error,
                cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> Run(
        string root, bool execute, bool allowElevation, PackageHost host, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var configuration = await PackagesConfiguration.Read(root, cancellationToken).ConfigureAwait(false);
        var setup = host.Setup(configuration, root);
        return execute
            ? await Execute(setup, allowElevation, output, error, cancellationToken).ConfigureAwait(false)
            : await Preview(setup, output, error, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> Preview(PackageSetup setup, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var plan = await setup.Plan(cancellationToken).ConfigureAwait(false);
        await SetupReport.WritePending(plan, static (id, action, privilege) => $"{id}: {action} ({Describe(privilege)})", output, cancellationToken).ConfigureAwait(false);
        await SetupReport.WriteProblems(plan, error, cancellationToken).ConfigureAwait(false);
        if (plan.PendingCount > 0)
        {
            await output.WriteLineAsync("Preview only. Pass --execute to install.".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        if (!plan.IsComplete)
        {
            return PlanCommand.FailureExitCode;
        }

        if (plan.PendingCount > 0)
        {
            return PlanCommand.DifferencesExitCode;
        }

        await SetupReport.WriteInstalled(plan, output, cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> Execute(
        PackageSetup setup, bool allowElevation, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var report = await setup.Apply(allowElevation, cancellationToken).ConfigureAwait(false);
        await SetupReport.WriteAttempts(report, output, cancellationToken).ConfigureAwait(false);
        await SetupReport.WritePending(report.Remaining, static (id, action, _) => $"{id}: still needed: {action}", output, cancellationToken).ConfigureAwait(false);
        await SetupReport.WriteProblems(report.Remaining, error, cancellationToken).ConfigureAwait(false);
        if (!report.IsComplete)
        {
            return PlanCommand.FailureExitCode;
        }

        await SetupReport.WriteInstalled(report.Remaining, output, cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static string Describe(PackageChangePrivilege privilege) => privilege switch
    {
        PackageChangePrivilege.Elevated => "elevated",
        PackageChangePrivilege.Unprivileged => "unprivileged",
        _ => "unsupported",
    };
}
