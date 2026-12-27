using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Adds the declared ufw rules that are missing, and enables ufw only after all of them were added. It keeps every other rule, and it stops
/// before the first change when an existing rule conflicts with a declared one.
/// </summary>
public sealed class UfwStep : IConvergenceStep
{
    private const string Program = "/usr/sbin/ufw";

    private readonly UfwDeclaration _declaration;
    private readonly IProcessRunner _privileged;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The rules. From a file they must come from <see cref="WorkstationConfiguration.ReadTrusted"/>, because root acts on them.</param>
    /// <param name="privileged">
    /// Runs <c>ufw</c> with administrator rights, also to read its state: a <see cref="SudoProcessRunner"/>, for a preview a
    /// <see cref="SudoProcessRunner.NonInteractive"/> one. The caller ends its elevation.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public UfwStep(UfwDeclaration declaration, IProcessRunner privileged)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(privileged);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _privileged = privileged;
    }

    /// <summary>Gets the directory that holds the files of the system, which only a test changes.</summary>
    public string SystemRoot { get; init; } = "/";

    /// <summary>Gets the bridge of the declared guest, whose rules only the <c>guestVm</c> section decides, or <see langword="null"/>.</summary>
    internal string? GuestBridge { get; init; }

    /// <inheritdoc />
    public string Name => "ufw";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (!File.Exists(Path.Join(SystemRoot, Program)))
        {
            return StepObservation.Blocked($"ufw is not installed: {Program} does not exist.");
        }

        var ipv6 = await Setting("etc/default/ufw", "IPV6", cancellationToken).ConfigureAwait(false);
        var startup = await Setting("etc/ufw/ufw.conf", "ENABLED", cancellationToken).ConfigureAwait(false);
        var rows = new UfwRows(await Ufw(["status"], cancellationToken).ConfigureAwait(false), GuestBridge);
        var active = rows.Header switch
        {
            "Status: active" => true,
            "Status: inactive" => false,
            _ => throw new InvalidOperationException("ufw printed a status that is not understood."),
        };
        if (!active)
        {
            await RequireNoStoredConflict(cancellationToken).ConfigureAwait(false);
        }

        var changes = _declaration.Rules
            .Where(rule => !rows.IsActive(rule, ipv6: false) || (ipv6 && rule.From is null && !rows.IsActive(rule, ipv6: true)))
            .Select(rule => Change($"add the ufw rule {rule.Description}", rule.Command))
            .ToList();
        if (!active || !startup)
        {
            changes.Add(Change("enable ufw", "--force", "enable"));
        }

        return StepGuard.Planned(changes);
    }).ConfigureAwait(false);

    private PlannedChange Change(string description, params string[] arguments) => StepGuard.Change(
        description, ChangePrivilege.Elevated, async token => await Ufw(arguments, token).ConfigureAwait(false));

    private async Task RequireNoStoredConflict(CancellationToken cancellationToken)
    {
        var stored = new UfwRows(await Ufw(["show", "added"], cancellationToken).ConfigureAwait(false), GuestBridge);
        if (!stored.Header.StartsWith("Added user rules", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("ufw printed stored rules that are not understood.");
        }

        foreach (var rule in _declaration.Rules)
        {
            stored.RequireNoStoredConflict(rule);
        }
    }

    /// <summary>Reads a setting that every account can read.</summary>
    private async Task<bool> Setting(string path, string key, CancellationToken cancellationToken)
    {
        var lines = await File.ReadAllLinesAsync(Path.Join(SystemRoot, path), cancellationToken).ConfigureAwait(false);
        string[] values =
        [
            .. lines.Select(static line => line.Split('#')[0].Trim())
                .Where(line => line.StartsWith(key + "=", StringComparison.Ordinal))
                .Select(line => line[(key.Length + 1)..].Trim().Trim('"', '\'')),
        ];
        return values switch
        {
            ["yes"] => true,
            ["no"] => false,
            _ => throw new InvalidOperationException($"/{path} must set {key} once, to yes or no."),
        };
    }

    private async Task<string> Ufw(string[] arguments, CancellationToken cancellationToken) => await HostProgram.Output(
        _privileged, HostProgram.StartInfo(Program, arguments), $"ufw {string.Join(' ', arguments)}", cancellationToken).ConfigureAwait(false);
}
