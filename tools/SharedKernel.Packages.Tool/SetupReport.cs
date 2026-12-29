using System.Globalization;
using SharedKernel.InputNormalization;

namespace SharedKernel.Packages.Tool;

/// <summary>Prints the pending steps, the package changes, and the problems that <c>plan</c> and <c>apply</c> report.</summary>
internal static class SetupReport
{
    /// <summary>
    /// Prints every pending step and package change in the order in which <c>apply</c> runs them, then the Homebrew packages that
    /// are installed and not declared, those with a newer version, and why Homebrew is left out.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="format">Builds a line from the ID of the phase or manager, the action, and the privilege.</param>
    /// <param name="output">The writer of the lines.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    public static async Task WritePending(
        PackageSetupPlan plan, Func<string, string, PackageChangePrivilege, string> format, TextWriter output, CancellationToken cancellationToken)
    {
        var steps = plan.Steps.Select(step => (step.Phase, Line: format(Id(step.Phase), step.Description, step.Privilege)));
        var changes = plan.Packages.Managers.SelectMany(manager => manager.Changes.Select(change => (
            PackageSetup.PhaseOf(manager.Manager),
            format(PackageManagers.Id(manager.Manager), PlanCommand.Action(change), SystemPackageInstaller.Classify(manager.Manager, change)))));
        var undeclared = plan.UndeclaredHomebrewPackages.Select(static name =>
            $"{PackageManagers.Id(PackageManagerKind.Brew)}: {name} is installed and not declared; it is not changed.");
        var upgrades = plan.HomebrewUpgrades.Select(static name => $"{PackageManagers.Id(PackageManagerKind.Brew)}: {name} has a newer version; it is not upgraded.");
        string[] notice = plan.HomebrewUpgradesNotice is { } reason ? [$"{PackageManagers.Id(PackageManagerKind.Brew)}: {reason}"] : [];
        string[] excluded = plan.ExcludedHomebrewOwner is { } owner
            ? [$"{PackageManagers.Id(PackageManagerKind.Brew)}: the excluded account {owner} owns Homebrew; its packages are left out."]
            : [];
        await Write([.. InOrder(steps.Concat(changes)), .. undeclared, .. upgrades, .. notice, .. excluded], output, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Prints the outcome of every attempt in the order in which it ran.</summary>
    public static async Task WriteAttempts(PackageSetupReport report, TextWriter output, CancellationToken cancellationToken)
    {
        var steps = report.Steps.Select(static execution => (
            execution.Step.Phase, Line: $"{Id(execution.Step.Phase)}: {execution.Step.Description}: {Outcome(execution.Outcome, execution.Detail)}"));
        var changes = report.Packages.Select(static execution => (
            PackageSetup.PhaseOf(execution.Manager), $"{PlanCommand.Describe(execution.Manager, execution.Change)}: {Outcome(execution.Outcome, execution.Detail)}"));
        await Write(InOrder(steps.Concat(changes)), output, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Prints what could not be determined: each problem of a phase, each missing program, and each unreadable manager.</summary>
    public static async Task WriteProblems(PackageSetupPlan plan, TextWriter error, CancellationToken cancellationToken)
    {
        foreach (var problem in plan.Problems)
        {
            await error.WriteLineAsync($"{Id(problem.Phase)}: {ControlCharacters.Escape(problem.Message)}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        await PackagesCommandLine.WriteMissing(error, plan.Packages.MissingTools, cancellationToken).ConfigureAwait(false);
        foreach (var manager in plan.Packages.Managers.Where(static manager => manager.Error is not null))
        {
            await PackagesCommandLine.WriteError(error, manager.Manager, manager.Error!, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Prints that nothing is pending.</summary>
    public static async Task WriteInstalled(PackageSetupPlan plan, TextWriter output, CancellationToken cancellationToken) =>
        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"All {plan.Packages.DeclaredCount} declared packages are installed.").AsMemory(),
            cancellationToken).ConfigureAwait(false);

    /// <summary>Orders the lines by phase. The sort is stable, so the lines of one phase keep their order.</summary>
    private static IEnumerable<string> InOrder(IEnumerable<(PackageSetupPhase Phase, string Line)> lines) =>
        lines.OrderBy(static line => line.Phase).Select(static line => line.Line);

    private static async Task Write(IEnumerable<string> lines, TextWriter output, CancellationToken cancellationToken)
    {
        foreach (var line in lines)
        {
            await output.WriteLineAsync(ControlCharacters.Escape(line).AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }

    private static string Id(PackageSetupPhase phase) => phase switch
    {
        PackageSetupPhase.Sources => "sources",
        PackageSetupPhase.Prerequisites => "prerequisites",
        PackageSetupPhase.Remotes => "remotes",
        PackageSetupPhase.Connections => "connections",
        PackageSetupPhase.Elevation => "elevation",
        PackageSetupPhase.Tools => "tools",
        PackageSetupPhase.BeforePackages => "beforePackages",
        PackageSetupPhase.Homebrew => "homebrew",
        PackageSetupPhase.Modules => "modules",
        PackageSetupPhase.AfterPackages => "afterPackages",
        PackageSetupPhase.Nix => "nix",
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    private static string Outcome(PackageChangeOutcome outcome, string? detail) => outcome switch
    {
        PackageChangeOutcome.Applied => "applied",
        PackageChangeOutcome.Unsupported => "unsupported",
        PackageChangeOutcome.ElevationDenied => "elevation denied; pass --allow-elevation",
        PackageChangeOutcome.ElevationUnavailable => "elevation unavailable",
        _ => "failed: " + (detail ?? "no detail"),
    };
}
