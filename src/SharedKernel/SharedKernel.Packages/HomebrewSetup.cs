using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Checks that Homebrew holds nothing that contradicts the declaration, and turns its analytics off when that is declared.</summary>
/// <param name="section">The <c>brew</c> section, or <see langword="null"/> when the declaration has none.</param>
/// <param name="declared">The declared formulae and casks.</param>
/// <param name="programs">Finds <c>brew</c> in the declared prefix.</param>
/// <param name="observer">Runs the read-only commands.</param>
/// <param name="installer">Runs the command that turns the analytics off.</param>
/// <param name="upgrades">Whether the available upgrades are read.</param>
internal sealed class HomebrewSetup(
    HomebrewDocument? section,
    IReadOnlyList<PackageRequirement> declared,
    PackagePrograms programs,
    IProcessRunner observer,
    IProcessRunner installer,
    HomebrewUpgradeCheck upgrades)
{
    private const string HomebrewCommand = "brew";
    private const string UnreadableAnalytics = "brew printed an analytics state that cannot be read.";
    private readonly HomebrewDocument _section = section ?? new HomebrewDocument();

    /// <summary>
    /// Lists the contradictions, or the pending analytics change when there is none. A contradiction leaves no step, so nothing
    /// is written while one exists. With declared packages, the package plan reports a Homebrew that cannot be used. The Homebrew of
    /// an excluded account needs nothing.
    /// </summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if ((section is null && declared.Count == 0) || programs.ExcludedHomebrewOwner is not null)
        {
            return SetupObservation.Nothing;
        }

        if (programs.Find(HomebrewCommand) is not { } brew)
        {
            return declared.Count > 0 ? SetupObservation.Nothing : SetupObservation.Unknown(programs.Problem(PackageManagerKind.Brew)!);
        }

        var formulae = await List(brew, ["--formula", "-1"], cancellationToken).ConfigureAwait(false);
        var casks = await List(brew, ["--cask", "-1"], cancellationToken).ConfigureAwait(false);
        var requested = await List(brew, ["--formula", "--installed-on-request", "-1"], cancellationToken).ConfigureAwait(false);
        if ((formulae.ErrorDetails ?? casks.ErrorDetails ?? requested.ErrorDetails) is { } unread)
        {
            return SetupObservation.Unknown(unread.Detail);
        }

        IReadOnlyList<string> undeclared =
        [
            .. requested.Value.Concat(casks.Value).Except(declared.Select(static package => package.Name.Value), StringComparer.Ordinal).Order(StringComparer.Ordinal),
        ];
        string[] problems = [.. Forbidden(formulae.Value, casks.Value), .. Contradicting(formulae.Value, casks.Value)];
        var observation = problems.Length > 0 ? new SetupObservation([], problems) : await ObserveAnalytics(brew, cancellationToken).ConfigureAwait(false);
        var (newer, notice) = await ReadUpgrades(brew, cancellationToken).ConfigureAwait(false);
        return observation with { Undeclared = undeclared, Upgrades = newer, UpgradesNotice = notice };
    }

    /// <summary>Returns the packages with a newer version, or why they are not known, which is no problem of the host.</summary>
    private async Task<(IReadOnlyList<string> Names, string? Notice)> ReadUpgrades(string brew, CancellationToken cancellationToken)
    {
        if (!_section.ReportOutdated || upgrades == HomebrewUpgradeCheck.Skip)
        {
            return ([], null);
        }

        if (upgrades == HomebrewUpgradeCheck.WithoutChanges && programs.HomebrewService is { } service)
        {
            return ([], $"the available upgrades are listed only after an apply, because brew outdated can update Homebrew when it runs as {service}.");
        }

        var (output, failure) = await PackageReaderSupport.Run(observer, brew, HomebrewCommand, ["outdated", "--quiet"], cancellationToken).ConfigureAwait(false);
        return failure is null ? ([.. Lines(output!).Order(StringComparer.Ordinal)], null) : ([], $"the available upgrades could not be read: {failure}");
    }

    private static string[] Lines(ProcessOutput output) =>
        output.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private async Task<Result<string[]>> List(string brew, string[] arguments, CancellationToken cancellationToken)
    {
        var (output, failure) = await PackageReaderSupport.Run(observer, brew, HomebrewCommand, ["list", .. arguments], cancellationToken).ConfigureAwait(false);
        return failure is null
            ? Result.Ok(Lines(output!))
            : Result.Error<string[]>(failure);
    }

    private IEnumerable<string> Forbidden(string[] formulae, string[] casks) =>
        from name in _section.Forbidden ?? []
        let isDeclared = declared.Any(package => package.Name.Value == name)
        where isDeclared || formulae.Contains(name, StringComparer.Ordinal) || casks.Contains(name, StringComparer.Ordinal)
        select $"{name} is forbidden and {(isDeclared ? "declared" : "installed")}; remove it before Homebrew is used.";

    private IEnumerable<string> Contradicting(string[] formulae, string[] casks)
    {
        foreach (var name in declared.Select(static package => package.Name.Value))
        {
            var isCask = _section.Casks?.Contains(name, StringComparer.Ordinal) == true;
            var (expected, other) = isCask ? (casks, formulae) : (formulae, casks);
            if (other.Contains(name, StringComparer.Ordinal) && !expected.Contains(name, StringComparer.Ordinal))
            {
                yield return isCask
                    ? $"{name} is declared as a cask and installed as a formula; it is not changed."
                    : $"{name} is declared as a formula and installed as a cask; it is not changed.";
            }
        }
    }

    private async Task<SetupObservation> ObserveAnalytics(string brew, CancellationToken cancellationToken)
    {
        if (!_section.DisableAnalytics)
        {
            return SetupObservation.Nothing;
        }

        var enabled = await AnalyticsEnabled(brew, cancellationToken).ConfigureAwait(false);
        if (enabled.IsFailure)
        {
            return SetupObservation.Unknown(enabled.ErrorDetails.Detail);
        }

        return enabled.Value
            ? new SetupObservation(
                [new SetupStep("turn off the Homebrew analytics", PackageChangePrivilege.Unprivileged, async token => await TurnOff(brew, token).ConfigureAwait(false))], [])
            : SetupObservation.Nothing;
    }

    private async Task<Result> TurnOff(string brew, CancellationToken cancellationToken)
    {
        var (_, failure) = await PackageReaderSupport.Run(installer, brew, HomebrewCommand, ["analytics", "off"], cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return Result.Error(failure);
        }

        var enabled = await AnalyticsEnabled(brew, cancellationToken).ConfigureAwait(false);
        if (enabled.IsFailure)
        {
            return enabled.ToResult();
        }

        return enabled.Value ? Result.Error("The Homebrew analytics are still on.") : Result.Ok();
    }

    private async Task<Result<bool>> AnalyticsEnabled(string brew, CancellationToken cancellationToken)
    {
        var (output, failure) = await PackageReaderSupport.Run(observer, brew, HomebrewCommand, ["analytics"], cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return Result.Error<bool>(failure);
        }

        var state = output!.StandardOutput;
        if (state.Contains("enabled", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Ok(true);
        }

        return state.Contains("disabled", StringComparison.OrdinalIgnoreCase) ? Result.Ok(false) : Result.Error<bool>(UnreadableAnalytics);
    }
}
