using SharedKernel.Convergence;

namespace SharedKernel.Packages;

/// <summary>Describes the plan and the report of a <see cref="PackageSetup"/> as the changes of one convergence step.</summary>
internal static class PackageStepText
{
    /// <summary>Returns each pending step and package change once, in the order of the phases.</summary>
    /// <param name="plan">The plan.</param>
    public static (string Description, ChangePrivilege Privilege)[] Pending(PackageSetupPlan plan)
    {
        var steps = plan.Steps.Select(static step => (step.Phase, step.Description, step.Privilege));
        var packages = plan.Packages.Managers.SelectMany(static manager => manager.Changes.Select(change =>
            (Phase: PackageSetup.PhaseOf(manager.Manager), Description: Describe(manager.Manager, change), Privilege: SystemPackageInstaller.Classify(manager.Manager, change))));
        return
        [
            .. steps.Concat(packages).OrderBy(static entry => entry.Phase).DistinctBy(static entry => entry.Description)
                .Select(static entry => (entry.Description, Privilege(entry.Privilege))),
        ];
    }

    /// <summary>Returns what the plan could not determine.</summary>
    /// <param name="plan">The plan.</param>
    public static string[] Problems(PackageSetupPlan plan) =>
    [
        .. plan.Problems.Select(static problem => problem.Message),
        .. plan.Packages.MissingTools.Select(static tool =>
            $"{tool.Detail ?? $"{tool.Executable} was not found on PATH."} The declared {PackageManagers.Id(tool.Manager)} packages await it."),
        .. plan.Packages.Managers.Where(static manager => manager.Error is not null)
            .Select(static manager => $"{PackageManagers.Id(manager.Manager)}: {manager.Error}"),
    ];

    /// <summary>Returns each step and package change that was not applied, and why.</summary>
    /// <param name="report">The report.</param>
    public static (string Description, string Reason)[] Failures(PackageSetupReport report) =>
    [
        .. report.Steps.Where(static step => step.Outcome != PackageChangeOutcome.Applied)
            .Select(static step => (step.Step.Description, Reason(step.Outcome, step.Detail))),
        .. report.Packages.Where(static package => package.Outcome != PackageChangeOutcome.Applied)
            .Select(static package => (Describe(package.Manager, package.Change), Reason(package.Outcome, package.Detail))),
    ];

    private static string Describe(PackageManagerKind manager, PackageChange change) => change.Kind == PackageChangeKind.Install
        ? $"install the {PackageManagers.Id(manager)} package {change.Requirement}"
        : $"change the {PackageManagers.Id(manager)} package {change.Requirement.Name} from {change.InstalledVersion} to {change.Requirement.Version}";

    private static string Reason(PackageChangeOutcome outcome, string? detail) => detail ?? outcome switch
    {
        PackageChangeOutcome.ElevationDenied => "Elevation is not allowed.",
        PackageChangeOutcome.ElevationUnavailable => "Elevation is not available.",
        PackageChangeOutcome.Unsupported => "The change is not supported.",
        _ => "No reason was given.",
    };

    private static ChangePrivilege Privilege(PackageChangePrivilege privilege) => privilege switch
    {
        PackageChangePrivilege.Unprivileged => ChangePrivilege.Unprivileged,
        PackageChangePrivilege.Elevated => ChangePrivilege.Elevated,
        _ => ChangePrivilege.Unsupported,
    };
}
