using System.CommandLine;
using System.Globalization;
using SharedKernel.CommandLine;
using SharedKernel.InputNormalization;
using SharedKernel.Results;

namespace SharedKernel.Packages.Tool;

/// <summary>
/// Implements <c>updates</c>: has <see cref="PackageInventory"/> judge the newest stable version of each declared cargo
/// and npm package that is installed against advisories and the minimum release age, and prints the decisions. It
/// contacts the network only with <c>--allow-network</c> and changes nothing.
/// </summary>
internal static class UpdatesCommand
{
    /// <summary>The message printed when the network was not allowed.</summary>
    public const string RefusalMessage =
        "updates asks osv.dev, crates.io and registry.npmjs.org about the declared packages. Pass --allow-network to allow it. Nothing was contacted.";

    private const string AgeOptionName = "--minimum-release-age-days";

    /// <summary>Builds the <c>updates</c> command.</summary>
    public static Command Create(string workingDirectory, PackageHost host, Func<UpdateSources> createSources)
    {
        var rootOption = new RootOption(workingDirectory);
        var ageOption = MinimumAgeOption();
        var networkOption = new System.CommandLine.Option<bool>("--allow-network")
        {
            Description = "Required. Allows requests to osv.dev, crates.io, and registry.npmjs.org. Without it nothing is contacted and the command refuses.",
        };
        var pinnedOption = new System.CommandLine.Option<bool>("--include-pinned")
        {
            Description = "Also checks the packages that are pinned to an exact version, from their pin. The declaration is not edited.",
        };
        var command = new Command("updates", "Judge the newest stable version of each declared cargo and npm package against advisories and the minimum release age. Changes nothing.")
        {
            rootOption,
            ageOption,
            networkOption,
            pinnedOption,
        };
        command.SetAction(async (parseResult, cancellationToken) => await PackagesCommandLine.Execute(
            parseResult,
            async (output, error) => await Run(
                rootOption.GetExistingDirectory(parseResult),
                new UpdatesOptions(
                    parseResult.GetValue(networkOption) ? NetworkAccess.Allowed : NetworkAccess.Denied,
                    parseResult.GetValue(ageOption),
                    parseResult.GetValue(pinnedOption)),
                host,
                createSources,
                output,
                error,
                cancellationToken).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false));
        return command;
    }

    /// <summary>
    /// Returns 0 when every lookup succeeded and the decisions were printed, and <see cref="PlanCommand.FailureExitCode"/>
    /// when the network was not allowed, the configuration or a flag is invalid, a tool is missing or unreadable, any
    /// lookup failed, or anything could not be checked (an unsupported manager, a package that is not on its registry).
    /// No decision is printed for a manager whose lookups failed; the other packages are still judged and printed, so a
    /// green exit code always means a complete result.
    /// </summary>
    public static async Task<int> Run(
        string root,
        UpdatesOptions options,
        PackageHost host,
        Func<UpdateSources> createSources,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        if (options.Access != NetworkAccess.Allowed)
        {
            await error.WriteLineAsync(RefusalMessage.AsMemory(), cancellationToken).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        var configuration = await PackagesConfiguration.Read(root, cancellationToken).ConfigureAwait(false);
        var minimumAge = ResolveMinimumAge(configuration, options.MinimumAgeDays);
        if (minimumAge.IsFailure)
        {
            await error.WriteLineAsync(ControlCharacters.Escape(minimumAge.ErrorDetails.Detail).AsMemory(), cancellationToken).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        var inventory = await host.Setup(configuration, root).Inventory(cancellationToken).ConfigureAwait(false);
        var report = await inventory.CheckUpdates(
            options.Select(configuration.Packages), minimumAge.Value, options.Access, createSources, options.IncludePinned, cancellationToken).ConfigureAwait(false);
        foreach (var manager in report.Unsupported)
        {
            await output.WriteLineAsync($"{PackageManagers.Id(manager)}: not supported by updates, which has release dates for cargo and npm only; skipped.".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        if (report.MissingTools.Count > 0)
        {
            await PackagesCommandLine.WriteMissing(error, report.MissingTools, cancellationToken).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        if (report.Managers.Count == 0)
        {
            await output.WriteLineAsync("No cargo or npm packages are declared; nothing to check.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return report.HasSkipped ? PlanCommand.FailureExitCode : 0;
        }

        foreach (var manager in report.Managers)
        {
            await Write(manager, configuration.Packages.For(manager.Manager), output, error, cancellationToken).ConfigureAwait(false);
        }

        if (report.HasFailure)
        {
            return PlanCommand.FailureExitCode;
        }

        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{report.UpdateCount} of {report.CheckedCount} checked packages have a newer stable version.").AsMemory(), cancellationToken).ConfigureAwait(false);
        if (report.HasSkipped)
        {
            await error.WriteLineAsync("Some packages were not checked (see above), so this result is incomplete.".AsMemory(), cancellationToken).ConfigureAwait(false);
            return PlanCommand.FailureExitCode;
        }

        return 0;
    }

    /// <summary>Creates the optional release-age override for update review.</summary>
    public static System.CommandLine.Option<int?> MinimumAgeOption() => new(AgeOptionName)
    {
        Description = "Days a release must have been public before it is allowed, 0 to 3650. Defaults to minimumReleaseAgeDays in the configuration; one of the two is required.",
        HelpName = "days",
    };

    /// <summary>Resolves the release-age override or the repository setting required to review updates.</summary>
    public static Result<MinimumReleaseAge> ResolveMinimumAge(PackagesConfiguration configuration, int? overrideDays)
    {
        if (overrideDays is { } days)
        {
            return MinimumReleaseAge.FromDays(days, AgeOptionName);
        }

        return configuration.MinimumReleaseAge is { } configured
            ? Result.Ok(configured)
            : Result.Error<MinimumReleaseAge>($"Give {AgeOptionName} or set minimumReleaseAgeDays in {PackagesConfiguration.RelativePath}.");
    }

    private static async Task Write(
        ManagerUpdates manager, IReadOnlyList<PackageRequirement> declared, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var id = PackageManagers.Id(manager.Manager);
        foreach (var pinned in manager.Pinned)
        {
            await output.WriteLineAsync($"{id}: {pinned.Name} is pinned to {pinned.Version}; not checked.".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        foreach (var unknown in manager.NotOnRegistry)
        {
            await output.WriteLineAsync($"{id}: {unknown} is not on the registry; not checked.".AsMemory(), cancellationToken).ConfigureAwait(false);
        }

        if (manager.Error is not null)
        {
            await PackagesCommandLine.WriteError(error, manager.Manager, manager.Error, cancellationToken).ConfigureAwait(false);
            return;
        }

        foreach (var decision in manager.Decisions)
        {
            var candidate = decision.Candidate;
            var pin = declared.FirstOrDefault(requirement => requirement.Name == candidate.Package)?.Version is { } version ? $" (pinned to {version})" : string.Empty;
            await output.WriteLineAsync($"{id}: {decision.Kind} {candidate.Package} {candidate.InstalledVersion} -> {candidate.CandidateVersion}{pin}: {decision.Reason}".AsMemory(), cancellationToken).ConfigureAwait(false);
        }
    }
}
