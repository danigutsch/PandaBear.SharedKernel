using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;

namespace SharedKernel.Packages.Tool;

/// <summary>
/// Implements <c>plan</c>: reads the declaration, has <see cref="PackageSetup"/> compare it with the host, and prints the
/// pending setup steps and the packages that are missing or at another version. It changes nothing.
/// </summary>
internal static class PlanCommand
{
    /// <summary>Builds the <c>plan</c> command.</summary>
    /// <param name="workingDirectory">The directory that a relative path and the default root are resolved from.</param>
    /// <param name="host">The programs of this host.</param>
    public static Command Create(string workingDirectory, PackageHost host)
    {
        var rootOption = new RootOption(workingDirectory);
        var command = new Command("plan", "Report the pending setup steps and the declared packages that are not installed or are at another version. Changes nothing.")
        {
            rootOption,
        };
        command.SetAction(async (parseResult, ct) => await PackagesCommandLine.Execute(
            parseResult,
            async (output, error) => await Run(
                PackagesCommandLine.Root(rootOption, parseResult), manager: null, host, output, error, ct).ConfigureAwait(false)).ConfigureAwait(false));
        return command;
    }

    /// <summary>
    /// Returns 0 when nothing is pending, <see cref="PackageExitCodes.Differences"/> when something is missing or differs, and
    /// <see cref="PackageExitCodes.Failure"/> when a tool cannot be found or read or the configuration is invalid.
    /// Nothing is run before the configuration is valid. With <paramref name="manager"/>, only that manager is looked at.
    /// </summary>
    public static async Task<int> Run(
        string root, PackageManagerKind? manager, PackageHost host, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var configuration = await PackagesConfiguration.Read(root, ct).ConfigureAwait(false);
        var setup = host.Setup(configuration, root);
        var plan = manager is { } only
            ? await setup.Plan(only, ct).ConfigureAwait(false)
            : await setup.Plan(ct).ConfigureAwait(false);
        await PackageReportWriter.WritePending(plan, static (id, action, _) => $"{id}: {action}", output, ct).ConfigureAwait(false);
        await PackageReportWriter.WriteProblems(plan, error, ct).ConfigureAwait(false);
        if (!plan.IsComplete)
        {
            return PackageExitCodes.Failure;
        }

        if (plan.PendingCount == 0)
        {
            await PackageReportWriter.WriteInstalled(plan, output, ct).ConfigureAwait(false);
            return 0;
        }

        if (plan.Steps.Count > 0)
        {
            await output.WriteLineAsync(
                string.Create(CultureInfo.InvariantCulture, $"Setup steps pending: {plan.Steps.Count}.").AsMemory(), ct).ConfigureAwait(false);
        }

        await output.WriteLineAsync(
            string.Create(CultureInfo.InvariantCulture, $"{plan.Packages.ChangeCount} of {plan.Packages.DeclaredCount} declared packages need a change.").AsMemory(),
            ct).ConfigureAwait(false);
        return PackageExitCodes.Differences;
    }
}
