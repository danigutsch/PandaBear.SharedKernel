using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Enables and starts the declared systemd user units of the account that runs it, and reloads the user manager when a unit file changed.
/// It uses <c>/usr/bin/systemctl --user</c>, needs no elevation, and never stops, disables, or removes a unit.
/// </summary>
public sealed class UserUnitsStep : IConvergenceStep
{
    private const string NotFound = "LoadState=not-found";
    private const string NeedsReload = "NeedDaemonReload=yes";

    private readonly UserUnitsDeclaration _declaration;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The units.</param>
    /// <param name="runner">Runs <c>systemctl</c>. Starting a unit can take long, so give it a sufficient time limit.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public UserUnitsStep(UserUnitsDeclaration declaration, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runner = runner;
    }

    /// <inheritdoc />
    public string Name => "units";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        List<string> pending = [];
        foreach (var unit in _declaration.Units)
        {
            var state = await State(unit, cancellationToken).ConfigureAwait(false);
            if (!state.Contains("UnitFileState=enabled") || !state.Contains("ActiveState=active") || state.Contains(NeedsReload))
            {
                pending.Add(unit);
            }
        }

        var stale = await StaleUnits(cancellationToken).ConfigureAwait(false);
        if (pending.Count == 0 && stale.Count == 0)
        {
            return StepObservation.Satisfied();
        }

        var reload = stale.Count == 0 ? "reload the user manager" : $"reload the user manager for {string.Join(", ", stale)}";
        return StepObservation.Changes(
        [
            StepGuard.Change(reload, ChangePrivilege.Unprivileged, Reload),
            .. pending.Select(unit => StepGuard.Change(
                $"enable and start {unit}",
                ChangePrivilege.Unprivileged,
                async token => await Systemctl(["enable", "--now", unit], $"systemctl --user enable --now {unit}", token).ConfigureAwait(false))),
        ]);
    }).ConfigureAwait(false);

    private async Task Reload(CancellationToken cancellationToken)
    {
        await Systemctl(["daemon-reload"], "systemctl --user daemon-reload", cancellationToken).ConfigureAwait(false);
        var stale = await StaleUnits(cancellationToken).ConfigureAwait(false);
        if (stale.Count > 0)
        {
            throw new InvalidOperationException($"After the reload the user manager still has no current definition of {string.Join(", ", stale)}.");
        }
    }

    private async Task<List<string>> StaleUnits(CancellationToken cancellationToken)
    {
        List<string> stale = [];
        foreach (var unit in _declaration.ReloadUnits)
        {
            var state = await State(unit, cancellationToken).ConfigureAwait(false);
            if (!state.Contains("LoadState=loaded") || state.Contains(NeedsReload))
            {
                stale.Add(unit);
            }
        }

        return stale;
    }

    private async Task<HashSet<string>> State(string unit, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(
            "/usr/bin/systemctl", "--user", "show", "--property=LoadState,UnitFileState,ActiveState,NeedDaemonReload", unit);
        var output = await _runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
        var fields = HostProgram.Lines(output.StandardOutput).ToHashSet(StringComparer.Ordinal);
        return output.ExitCode == 0 || fields.Contains(NotFound) ? fields : throw HostProgram.Failed($"systemctl --user show {unit}", output);
    }

    private async Task Systemctl(string[] arguments, string action, CancellationToken cancellationToken) =>
        await HostProgram.Output(_runner, HostProgram.StartInfo("/usr/bin/systemctl", ["--user", .. arguments]), action, cancellationToken).ConfigureAwait(false);
}
