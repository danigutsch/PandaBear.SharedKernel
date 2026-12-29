using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Keeps Tailscale of a Windows host connected while nobody is signed in. The step changes no other preference and does not sign in to a tailnet.
/// </summary>
internal sealed class TailscaleStep : IConvergenceStep
{
    private readonly string? _executable;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="executable">The absolute path of <c>tailscale.exe</c>, or <see langword="null"/>, which blocks the step.</param>
    /// <param name="runner">Runs it.</param>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public TailscaleStep(TailscaleDeclaration declaration, string? executable, IProcessRunner runner)
    {
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _executable = executable;
        _runner = runner;
    }

    /// <inheritdoc />
    public string Name => "tailscale";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
        StepGuard.Planned(await IsUnattended(cancellationToken).ConfigureAwait(false)
            ? []
            : [StepGuard.Change("keep Tailscale connected while nobody is signed in", ChangePrivilege.Unprivileged, Apply)])).ConfigureAwait(false);

    private async Task Apply(CancellationToken cancellationToken)
    {
        _ = await Run("Setting the unattended mode of Tailscale", ["set", "--unattended"], cancellationToken).ConfigureAwait(false);
        if (!await IsUnattended(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Tailscale did not keep the unattended mode.");
        }
    }

    private async Task<bool> IsUnattended(CancellationToken cancellationToken)
    {
        var output = await Run("Reading the unattended mode of Tailscale", ["get", "unattended"], cancellationToken).ConfigureAwait(false);
        return output.Trim() switch
        {
            "true" => true,
            "false" => false,
            _ => throw new InvalidOperationException("Tailscale printed an unattended mode that is not understood."),
        };
    }

    private async Task<string> Run(string action, string[] arguments, CancellationToken cancellationToken) =>
        _executable is null
            ? throw new InvalidOperationException("Tailscale is not installed.")
            : await HostProgram.Output(_runner, HostProgram.StartInfo(_executable, arguments), action, cancellationToken).ConfigureAwait(false);
}
