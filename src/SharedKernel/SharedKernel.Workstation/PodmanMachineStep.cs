using SharedKernel.Convergence;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Creates and starts the default virtual machine of Podman when the account has no machine at all. A present machine, running or not, is never
/// changed or started.
/// </summary>
public sealed class PodmanMachineStep : IConvergenceStep
{
    private readonly PodmanMachineDeclaration _declaration;
    private readonly IProcessRunner _runner;

    /// <summary>Creates the step.</summary>
    /// <param name="declaration">The program.</param>
    /// <param name="runner">Runs <c>podman</c> as the account. An apply downloads an image, so it needs a runner without a short time limit.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="declaration"/> is invalid.</exception>
    public PodmanMachineStep(PodmanMachineDeclaration declaration, IProcessRunner runner)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        DeclarationRules.ThrowIfInvalid(declaration.Problem, nameof(declaration));
        _declaration = declaration;
        _runner = runner;
    }

    /// <inheritdoc />
    public string Name => "podman-machine";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(async () =>
    {
        if (!File.Exists(_declaration.Program))
        {
            return StepObservation.Blocked($"{_declaration.Program} is not installed.");
        }

        var machines = await Run("list", "--quiet", cancellationToken).ConfigureAwait(false);
        return HostProgram.Lines(machines).Length > 0
            ? StepObservation.Satisfied()
            : StepObservation.Changes([StepGuard.Change(
                "create and start the default virtual machine of Podman, whose image is downloaded",
                ChangePrivilege.Unprivileged,
                async token => await Run("init", "--now", token).ConfigureAwait(false))]);
    }).ConfigureAwait(false);

    private async Task<string> Run(string command, string option, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(_declaration.Program, "machine", command, option);
        ProcessEnvironment.Remove(startInfo, ["CONTAINER_HOST", "CONTAINER_CONNECTION"]);
        return await HostProgram.Output(_runner, startInfo, $"podman machine {command}", cancellationToken).ConfigureAwait(false);
    }
}
