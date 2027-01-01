using System.Globalization;
using SharedKernel.InputNormalization;

namespace SharedKernel.Packages;

/// <summary>Prints the pending steps, the package changes, and the problems that a comparison or an installation reports.</summary>
public static class PackageReportWriter
{
    /// <summary>
    /// Prints every pending step and package change in the order in which <c>apply</c> runs them, then the Homebrew packages that
    /// are installed and not declared, those with a newer version, and why Homebrew is left out.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="format">Builds a line from the ID of the phase or manager, the action, and the privilege.</param>
    /// <param name="output">The writer of the lines.</param>
    /// <param name="ct">Cancels the writes.</param>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task WritePending(
        PackageSetupPlan plan, Func<string, string, PackageChangePrivilege, string> format, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(output);
        var steps = plan.Steps.Select(step => (step.Phase, Line: format(Id(step.Phase), step.Description, step.Privilege)));
        var changes = plan.Packages.Managers.SelectMany(manager => manager.Changes.Select(change => (
            PackageSetup.PhaseOf(manager.Manager),
            format(PackageManagers.Id(manager.Manager), Action(change), SystemPackageInstaller.Classify(manager.Manager, change)))));
        var undeclared = plan.UndeclaredHomebrewPackages.Select(static name =>
            $"{PackageManagers.Id(PackageManagerKind.Brew)}: {name} is installed and not declared; it is not changed.");
        var upgrades = plan.HomebrewUpgrades.Select(static name => $"{PackageManagers.Id(PackageManagerKind.Brew)}: {name} has a newer version; it is not upgraded.");
        string[] notice = plan.HomebrewUpgradesNotice is { } reason ? [$"{PackageManagers.Id(PackageManagerKind.Brew)}: {reason}"] : [];
        string[] excluded = plan.ExcludedHomebrewOwner is { } owner
            ? [$"{PackageManagers.Id(PackageManagerKind.Brew)}: the excluded account {owner} owns Homebrew; its packages are left out."]
            : [];
        await Write([.. InOrder(steps.Concat(changes)), .. undeclared, .. upgrades, .. notice, .. excluded], output, ct).ConfigureAwait(false);
    }

    /// <summary>Prints the outcome of every attempt in the order in which it ran.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task WriteAttempts(PackageSetupReport report, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(output);
        var steps = report.Steps.Select(static execution => (
            execution.Step.Phase, Line: $"{Id(execution.Step.Phase)}: {execution.Step.Description}: {Outcome(execution.Outcome, execution.Detail)}"));
        var changes = report.Packages.Select(static execution => (
            PackageSetup.PhaseOf(execution.Manager), $"{PackageManagers.Id(execution.Manager)}: {Action(execution.Change)}: {Outcome(execution.Outcome, execution.Detail)}"));
        await Write(InOrder(steps.Concat(changes)), output, ct).ConfigureAwait(false);
    }

    /// <summary>Prints what could not be determined: each problem of a phase, each missing program, and each unreadable manager.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task WriteProblems(PackageSetupPlan plan, TextWriter error, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(error);
        foreach (var problem in plan.Problems)
        {
            await error.WriteLineAsync($"{Id(problem.Phase)}: {ControlCharacters.Escape(problem.Message)}".AsMemory(), ct).ConfigureAwait(false);
        }

        await WriteMissing(error, plan.Packages.MissingTools, ct).ConfigureAwait(false);
        foreach (var manager in plan.Packages.Managers.Where(static manager => manager.Error is not null))
        {
            await WriteError(error, manager.Manager, manager.Error!, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Prints that nothing is pending.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task WriteInstalled(PackageSetupPlan plan, TextWriter output, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(output);
        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"All {plan.Packages.DeclaredCount} declared packages are installed.").AsMemory(),
            ct).ConfigureAwait(false);
    }

    /// <summary>Prints why each program cannot be used.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task WriteMissing(TextWriter error, IReadOnlyList<MissingTool> missing, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(missing);
        foreach (var tool in missing)
        {
            var id = PackageManagers.Id(tool.Manager);
            var line = tool.Detail is { } detail
                ? $"{id}: {ControlCharacters.Escape(detail)} The declared packages await it."
                : $"{tool.Executable} was not found on PATH; the declared {id} packages await it.";
            await error.WriteLineAsync(line.AsMemory(), ct).ConfigureAwait(false);
        }
    }

    /// <summary>Prints <paramref name="detail"/> for <paramref name="manager"/> with its control characters escaped.</summary>
    /// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
    public static async Task WriteError(TextWriter error, PackageManagerKind manager, string detail, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(error);
        ArgumentNullException.ThrowIfNull(detail);
        await error.WriteLineAsync($"{PackageManagers.Id(manager)}: {ControlCharacters.Escape(detail)}".AsMemory(), ct).ConfigureAwait(false);
    }

    private static string Action(PackageChange change) => change.Kind == PackageChangeKind.Install
        ? $"install {change.Requirement}"
        : $"change {change.Requirement.Name} from {change.InstalledVersion} to {change.Requirement.Version}";

    /// <summary>Orders the lines by phase. The sort is stable, so the lines of one phase keep their order.</summary>
    private static IEnumerable<string> InOrder(IEnumerable<(PackageSetupPhase Phase, string Line)> lines) =>
        lines.OrderBy(static line => line.Phase).Select(static line => line.Line);

    private static async Task Write(IEnumerable<string> lines, TextWriter output, CancellationToken ct)
    {
        foreach (var line in lines)
        {
            await output.WriteLineAsync(ControlCharacters.Escape(line).AsMemory(), ct).ConfigureAwait(false);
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
