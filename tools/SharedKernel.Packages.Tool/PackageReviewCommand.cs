using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;

namespace SharedKernel.Packages.Tool;

/// <summary>Opens package review and accepts confirmed declaration edits when both streams are terminal streams.</summary>
internal static class PackageReviewCommand
{
    /// <summary>Builds the package review command.</summary>
    public static Command Create(string workingDirectory, PackageHost host, Func<UpdateSources> createSources, PackageReviewTerminal terminal)
    {
        var rootOption = new RootOption(workingDirectory);
        var networkOption = new Option<bool>("--allow-network")
        {
            Description = "Allows update lookups at osv.dev, crates.io and registry.npmjs.org. The default reviews the declaration and installed state.",
        };
        var ageOption = UpdatesCommand.MinimumAgeOption();
        var managerOption = new Option<string?>("--manager")
        {
            Description = "Reviews only the packages of this package manager. The default reviews every declared manager.",
            HelpName = "manager",
        };
        managerOption.AcceptOnlyFromAmong([.. PackageManagers.Ids]);
        var command = new Command("review", "Review package declarations, installed differences, and optional update decisions. Confirm changes to the declaration in a terminal.")
        {
            rootOption,
            networkOption,
            ageOption,
            managerOption,
        };
        command.SetAction(async (parseResult, cancellationToken) => await PackagesCommandLine.Execute(
            parseResult,
            async (output, error) =>
            {
                var root = rootOption.GetExistingDirectory(parseResult);
                var options = new UpdatesOptions(
                    parseResult.GetValue(networkOption) ? NetworkAccess.Allowed : NetworkAccess.Denied,
                    parseResult.GetValue(ageOption),
                    Manager: PackageManagers.TryParse(parseResult.GetValue(managerOption), out var manager) ? manager : null);
                return terminal.IsInteractive()
                    ? await RunInteractive(root, options, host, createSources, terminal, error, cancellationToken).ConfigureAwait(false)
                    : await RunRedirected(root, options, host, createSources, output, error, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    private static async Task<int> RunRedirected(
        string root,
        UpdatesOptions options,
        PackageHost host,
        Func<UpdateSources> createSources,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken) => options.Access == NetworkAccess.Allowed
            ? await UpdatesCommand.Run(root, options, host, createSources, output, error, cancellationToken).ConfigureAwait(false)
            : await PlanCommand.Run(root, options.Manager, host, output, error, cancellationToken).ConfigureAwait(false);

    private static async Task<int> RunInteractive(
        string root,
        UpdatesOptions options,
        PackageHost host,
        Func<UpdateSources> createSources,
        PackageReviewTerminal terminal,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        var edit = await PackageConfigurationEdit.Open(root, cancellationToken).ConfigureAwait(false);
        var configuration = edit.Configuration;
        MinimumReleaseAge? age = null;
        if (options.Access == NetworkAccess.Allowed)
        {
            var minimumAge = UpdatesCommand.ResolveMinimumAge(configuration, options.MinimumAgeDays);
            if (minimumAge.IsFailure)
            {
                await error.WriteLineAsync(ControlCharacters.Escape(minimumAge.ErrorDetails.Detail).AsMemory(), cancellationToken).ConfigureAwait(false);
                return PlanCommand.FailureExitCode;
            }

            age = minimumAge.Value;
        }

        var declared = options.Select(configuration.Packages);
        var inventory = await host.Setup(configuration, root).Inventory(cancellationToken).ConfigureAwait(false);
        var plan = await inventory.Plan(declared, cancellationToken).ConfigureAwait(false);
        var updates = age is null
            ? null
            : await inventory.CheckUpdates(declared, age, options.Access, createSources, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var session = new PackageReviewSession(declared, plan, updates, edit) { Only = options.Manager };
        var exitCode = terminal.Run(session, cancellationToken);
        if (session.ConfirmedEdit is { } confirmed)
        {
            await edit.Save(confirmed, cancellationToken).ConfigureAwait(false);
        }

        return exitCode;
    }
}
