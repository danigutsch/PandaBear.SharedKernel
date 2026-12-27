using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Gives <c>brew</c> a fixed environment: no update of Homebrew or of other packages, no cleanup, no <c>sudo</c> unless it is
/// allowed, no other <c>HOMEBREW_*</c> variable of the caller, and no forge token. Every other program goes to <paramref name="others"/> unchanged.
/// </summary>
/// <param name="brew">The absolute path of <c>brew</c>.</param>
/// <param name="sudo">The credentials of a <c>brew</c> that may start <c>sudo</c>, or <see langword="null"/> when it may not.</param>
/// <param name="changes">Whether the runner is for commands that change the host, which are those that start <c>sudo</c>.</param>
/// <param name="homeDirectory">The directory that <c>brew</c> starts in.</param>
/// <param name="inner">Runs <c>brew</c>.</param>
/// <param name="others">Runs every other program, once <c>sudo</c> forgot the credentials that <c>brew</c> made it cache.</param>
internal sealed class HomebrewRunner(string brew, HomebrewSudo? sudo, bool changes, string homeDirectory, IProcessRunner inner, IProcessRunner others) : IProcessRunner
{
    private static readonly string[] Settings =
    [
        "HOMEBREW_NO_AUTO_UPDATE", "HOMEBREW_NO_INSTALL_UPGRADE", "HOMEBREW_NO_INSTALL_CLEANUP", "HOMEBREW_NO_INSTALLED_DEPENDENTS_CHECK",
    ];

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The program is another one than <c>brew</c>, and could elevate with the credentials of <c>brew</c>.</exception>
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        if (startInfo.FileName != brew)
        {
            // WHY: The package managers after Homebrew, and the reads of the others after an installation, are programs from PATH.
            if (sudo is { MayHaveCredentials: true } && await sudo.End(cancellationToken).ConfigureAwait(false) is { IsFailure: true } kept)
            {
                throw new InvalidOperationException(kept.ErrorDetails!.Detail);
            }

            return await others.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
        }

        startInfo.WorkingDirectory = homeDirectory;
        ProcessEnvironment.RemoveForgeTokens(startInfo);
        ProcessEnvironment.Remove(startInfo, startInfo.Environment.Keys.Where(static name => name.StartsWith("HOMEBREW_", StringComparison.OrdinalIgnoreCase)));
        startInfo.Environment["LC_ALL"] = "C";
        foreach (var setting in Settings)
        {
            startInfo.Environment[setting] = "1";
        }

        if (sudo is null)
        {
            startInfo.Environment["HOMEBREW_NO_SUDO"] = "1";
        }
        else if (changes)
        {
            sudo.Started();
        }

        return await inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
    }
}
