using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>Runs each program through <c>sudo</c> from its fixed system path, so <c>PATH</c> never selects what runs elevated.</summary>
internal sealed class SudoProcessRunner(IProcessRunner inner) : IProcessRunner
{
    /// <summary>The only program that elevates.</summary>
    public const string Sudo = "/usr/bin/sudo";

    /// <inheritdoc />
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        startInfo.ArgumentList.Insert(0, "--");
        startInfo.ArgumentList.Insert(1, startInfo.FileName);
        startInfo.FileName = Sudo;
        return await inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
    }
}
