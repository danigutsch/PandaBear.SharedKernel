using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>Runs nothing. It stands for <c>sudo</c> while elevation is not allowed, so a plan fails only when it must read as root.</summary>
/// <param name="name">The name of the step, for the message.</param>
internal sealed class ElevationRequiredRunner(string name) : IProcessRunner
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Always.</exception>
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken) =>
        throw new InvalidOperationException($"only root can read the state of {name}. Add --allow-elevation to allow sudo.");
}
