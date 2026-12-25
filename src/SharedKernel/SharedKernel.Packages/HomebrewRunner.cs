using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Gives <c>brew</c> a fixed environment: no update of Homebrew or of other packages, no cleanup, no <c>sudo</c> unless it is
/// allowed, no other <c>HOMEBREW_*</c> variable of the caller, and no forge token. Every other program goes to <paramref name="others"/> unchanged.
/// </summary>
/// <param name="brew">The absolute path of <c>brew</c>.</param>
/// <param name="allowSudo">Whether <c>brew</c> may start <c>sudo</c>.</param>
/// <param name="homeDirectory">The directory that <c>brew</c> starts in.</param>
/// <param name="inner">Runs <c>brew</c>.</param>
/// <param name="others">Runs every other program.</param>
internal sealed class HomebrewRunner(string brew, bool allowSudo, string homeDirectory, IProcessRunner inner, IProcessRunner others) : IProcessRunner
{
    private static readonly string[] Settings =
    [
        "HOMEBREW_NO_AUTO_UPDATE", "HOMEBREW_NO_INSTALL_UPGRADE", "HOMEBREW_NO_INSTALL_CLEANUP", "HOMEBREW_NO_INSTALLED_DEPENDENTS_CHECK",
    ];

    /// <inheritdoc />
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        if (startInfo.FileName != brew)
        {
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

        if (!allowSudo)
        {
            startInfo.Environment["HOMEBREW_NO_SUDO"] = "1";
        }

        return await inner.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
    }
}
