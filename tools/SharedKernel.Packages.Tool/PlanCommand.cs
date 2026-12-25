using System.Globalization;

namespace SharedKernel.Packages.Tool;

/// <summary>
/// Implements <c>plan</c>: reads the declaration, has <see cref="PackageSetup"/> compare it with the host, and prints the
/// pending setup steps and the packages that are missing or at another version. It changes nothing.
/// </summary>
internal static class PlanCommand
{
    /// <summary>The exit code when a setup step is pending or a declared package is missing or at another version.</summary>
    public const int DifferencesExitCode = 1;

    /// <summary>The exit code when the result cannot be known: the configuration is invalid or a tool is missing or cannot be read.</summary>
    public const int FailureExitCode = 2;

    /// <summary>Describes what a change does.</summary>
    public static string Action(PackageChange change) => change.Kind == PackageChangeKind.Install
        ? $"install {change.Requirement}"
        : $"change {change.Requirement.Name} from {change.InstalledVersion} to {change.Requirement.Version}";

    /// <summary>Describes a change after the ID of the manager that owns it.</summary>
    public static string Describe(PackageManagerKind manager, PackageChange change) => $"{PackageManagers.Id(manager)}: {Action(change)}";

    /// <summary>
    /// Returns 0 when nothing is pending, <see cref="DifferencesExitCode"/> when something is missing or differs, and
    /// <see cref="FailureExitCode"/> when a tool cannot be found or read or the configuration is invalid.
    /// Nothing is run before the configuration is valid. With <paramref name="manager"/>, only that manager is looked at.
    /// </summary>
    public static async Task<int> Run(
        string root, PackageManagerKind? manager, PackageHost host, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var configuration = await PackagesConfiguration.Read(root, cancellationToken).ConfigureAwait(false);
        var setup = host.Setup(configuration, root);
        var plan = manager is { } only
            ? await setup.Plan(only, cancellationToken).ConfigureAwait(false)
            : await setup.Plan(cancellationToken).ConfigureAwait(false);
        await SetupReport.WritePending(plan, static (id, action, _) => $"{id}: {action}", output, cancellationToken).ConfigureAwait(false);
        await SetupReport.WriteProblems(plan, error, cancellationToken).ConfigureAwait(false);
        if (!plan.IsComplete)
        {
            return FailureExitCode;
        }

        if (plan.PendingCount == 0)
        {
            await SetupReport.WriteInstalled(plan, output, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (plan.Steps.Count > 0)
        {
            await output.WriteLineAsync(
                string.Create(CultureInfo.InvariantCulture, $"Setup steps pending: {plan.Steps.Count}.").AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"{plan.Packages.ChangeCount} of {plan.Packages.DeclaredCount} declared packages need a change.").AsMemory(),
            cancellationToken).ConfigureAwait(false);
        return DifferencesExitCode;
    }
}
