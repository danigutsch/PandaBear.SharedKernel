using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>A <c>plan</c> or <c>apply</c> of one step.</summary>
/// <param name="Configuration">The configuration, from <see cref="WorkstationCommandLine.Configuration"/>.</param>
/// <param name="Mode">What the command line asks for.</param>
internal sealed record StepRequest(WorkstationConfiguration Configuration, ModeRequest Mode) : ModeRequest(Mode)
{
    /// <summary>Returns what creates the steps of the configuration.</summary>
    /// <param name="host">The host.</param>
    /// <param name="sudo">Runs the programs of root, or <see langword="null"/> while elevation is not allowed.</param>
    public WorkstationSteps Steps(WorkstationHost host, SudoProcessRunner? sudo = null) => new(Configuration, Root, host, Apply, sudo);
}
