using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;

namespace SharedKernel.Packages.Tool;

/// <summary>
/// Implements <c>apply</c>: lists the changes and their privilege, and installs them only with <c>--execute</c>, elevated
/// ones only with <c>--allow-elevation</c>. After installing it reads the installed packages again.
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
            Description = "Allows the changes that run through sudo (apt, snap, Flatpak). Without it they are refused.",
        };
        var command = new Command("apply", "List what installing the declared packages would change, and install it only with --execute.")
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
        var (inventory, installer) = await host.Installation(configuration, cancellationToken).ConfigureAwait(false);
        var ports = new PackageApplyPorts(installer, SystemPackageInstaller.Classify, installer, (_, _) => allowElevation);
        var report = await new PackageConvergence(inventory).Run(configuration.Packages, execute, ports, cancellationToken).ConfigureAwait(false);
        if (!report.Plan.IsComplete)
        {
            await WriteUnreadable(report.Plan, error, cancellationToken).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        if (!execute)
        {
            return await Preview(report.Plan, output, cancellationToken).ConfigureAwait(false);
        }

        await WriteExecutions(report.Changes, output, cancellationToken).ConfigureAwait(false);
        return await WriteCheck(report, output, error, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> Preview(PackagePlanReport plan, TextWriter output, CancellationToken cancellationToken)
    {
        foreach (var manager in plan.Managers)
        {
            foreach (var change in manager.Changes)
            {
                var privilege = SystemPackageInstaller.Classify(manager.Manager, change) switch
                {
                    PackageChangePrivilege.Elevated => "elevated",
                    PackageChangePrivilege.Unprivileged => "unprivileged",
                    _ => "unsupported",
                };
                await output.WriteLineAsync($"{PlanCommand.Describe(manager.Manager, change)} ({privilege})".AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }

        if (plan.ChangeCount == 0)
        {
            await WriteInstalled(plan, output, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        await output.WriteLineAsync("Preview only. Pass --execute to install.".AsMemory(), cancellationToken).ConfigureAwait(false);
        return PlanCommand.DifferencesExitCode;
    }

    private static async Task WriteExecutions(IReadOnlyList<PackageChangeExecution> changes, TextWriter output, CancellationToken cancellationToken)
    {
        foreach (var execution in changes)
        {
            var outcome = execution.Outcome switch
            {
                PackageChangeOutcome.Applied => "applied",
                PackageChangeOutcome.Unsupported => "unsupported",
                PackageChangeOutcome.ElevationDenied => "elevation denied; pass --allow-elevation",
                PackageChangeOutcome.ElevationUnavailable => "elevation unavailable",
                _ => "failed: " + ControlCharacters.Escape(execution.Detail ?? "no detail"),
            };
            await output.WriteLineAsync($"{PlanCommand.Describe(execution.Manager, execution.Change)}: {outcome}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<int> WriteCheck(PackageConvergenceReport report, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var remaining = report.Remaining!;
        if (!remaining.IsComplete)
        {
            await WriteUnreadable(remaining, error, cancellationToken).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        foreach (var manager in remaining.Managers)
        {
            foreach (var change in manager.Changes)
            {
                var line = $"{PackageManagers.Id(manager.Manager)}: still needed: {PlanCommand.Action(change)}";
                await output.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
            }
        }

        if (!report.IsComplete)
        {
            return PlanCommand.FailureExitCode;
        }

        await WriteInstalled(remaining, output, cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static async Task WriteInstalled(PackagePlanReport plan, TextWriter output, CancellationToken cancellationToken) =>
        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"All {plan.DeclaredCount} declared packages are installed.").AsMemory(),
            cancellationToken).ConfigureAwait(false);

    private static async Task WriteUnreadable(PackagePlanReport plan, TextWriter error, CancellationToken cancellationToken)
    {
        await PackagesCommandLine.WriteMissing(error, plan.MissingTools, cancellationToken).ConfigureAwait(false);
        foreach (var manager in plan.Managers.Where(static manager => manager.Error is not null))
        {
            await PackagesCommandLine.WriteError(error, manager.Manager, manager.Error!, cancellationToken).ConfigureAwait(false);
        }
    }
}
