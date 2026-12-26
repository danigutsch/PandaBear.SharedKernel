using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Workstation.Tool;

/// <summary>A <c>plan</c> or <c>apply</c> of one step.</summary>
/// <param name="Configuration">The configuration.</param>
/// <param name="Root">The absolute root of the repository.</param>
/// <param name="ParseResult">The parsed command line.</param>
/// <param name="Apply">Whether to change the host.</param>
/// <param name="Output">Receives the changes.</param>
/// <param name="Error">Receives why a step is blocked or a change failed.</param>
internal sealed record StepRequest(
    WorkstationConfiguration Configuration, string Root, ParseResult ParseResult, bool Apply, TextWriter Output, TextWriter Error)
{
    /// <summary>Returns what creates the steps of the configuration.</summary>
    /// <param name="host">The host.</param>
    /// <param name="sudo">Runs the programs of root, or <see langword="null"/> while elevation is not allowed.</param>
    public WorkstationSteps Steps(WorkstationHost host, SudoProcessRunner? sudo = null) => new(Configuration, Root, host, Apply, sudo);
}
