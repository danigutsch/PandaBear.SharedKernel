using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Uses the same pinned SSH session for a native command requiring noninteractive sudo.</summary>
internal sealed class AdministrativeRunner(IProcessRunner guest) : IProcessRunner
{
    /// <inheritdoc />
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken) =>
        await guest.Run(Elevate(startInfo), forward, cancellationToken).ConfigureAwait(false);

    /// <summary>Builds a sudo invocation without interpreting arguments as shell code.</summary>
    internal static ProcessStartInfo Elevate(ProcessStartInfo command)
    {
        var elevated = new ProcessStartInfo("/usr/bin/sudo") { WorkingDirectory = command.WorkingDirectory };
        elevated.ArgumentList.Add("-n");
        elevated.ArgumentList.Add("--");
        elevated.ArgumentList.Add(command.FileName);
        foreach (var argument in command.ArgumentList)
        {
            elevated.ArgumentList.Add(argument);
        }

        return elevated;
    }
}
