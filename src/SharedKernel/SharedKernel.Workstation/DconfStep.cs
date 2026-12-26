using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Gives the dconf database of the account the declared values through <c>dconf</c>. Every other key stays. A value is one argument of the
/// program and never reaches a shell.
/// </summary>
public sealed class DconfStep : IConvergenceStep
{
    private const string Program = "/usr/bin/dconf";

    private readonly DconfDeclaration _declaration;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The keys.</param>
    /// <param name="runner">Runs <c>dconf</c> as the account, in its session.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public DconfStep(DconfDeclaration declaration, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runner = runner;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <inheritdoc />
    public string Name => "dconf";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (!File.Exists(Path.Join(SystemRoot, Program)))
        {
            return StepObservation.Blocked($"{Program} is not installed.");
        }

        List<PlannedChange> changes = [];
        foreach (var (key, value) in _declaration.Settings.OrderBy(static setting => setting.Key, StringComparer.Ordinal))
        {
            var present = await Read(key, cancellationToken).ConfigureAwait(false);
            if (present != value)
            {
                changes.Add(StepGuard.Change(
                    $"set the dconf key {key} to {value} (now {Shown(present)})",
                    ChangePrivilege.Unprivileged,
                    async token => await Write(key, value, token).ConfigureAwait(false)));
            }
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private static string Shown(string value) => value.Length == 0 ? "unset" : value;

    private async Task<string> Read(string key, CancellationToken cancellationToken)
    {
        var output = await HostProgram.Output(_runner, HostProgram.StartInfo(Program, "read", key), $"dconf read {key}", cancellationToken).ConfigureAwait(false);
        return output.Trim();
    }

    private async Task Write(string key, string value, CancellationToken cancellationToken)
    {
        _ = await HostProgram.Output(_runner, HostProgram.StartInfo(Program, "write", key, value), $"dconf write {key}", cancellationToken).ConfigureAwait(false);
        var present = await Read(key, cancellationToken).ConfigureAwait(false);
        if (present != value)
        {
            throw new InvalidOperationException($"{key} is {Shown(present)} after the write, not {value}. Declare the value in the form that dconf read prints.");
        }
    }
}
