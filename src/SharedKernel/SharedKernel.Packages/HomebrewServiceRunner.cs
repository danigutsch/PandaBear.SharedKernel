using System.Diagnostics;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Packages;

/// <summary>
/// Runs <c>brew</c> as the service account that owns its prefix, through <c>/usr/bin/sudo -k -n -H -u</c> with an environment of
/// two fixed variables. <c>sudo</c> neither asks for a password nor uses cached credentials, so the account needs a grant for this
/// one program. Only the commands of the setup are accepted, and a formula is named on the standard input of <c>brew bundle</c>,
/// so one grant without a pattern for names is enough. Every other program goes to <paramref name="others"/> unchanged.
/// </summary>
/// <param name="brew">The absolute path of <c>brew</c>.</param>
/// <param name="account">The declared service account.</param>
/// <param name="inner">Runs the commands that only read.</param>
/// <param name="runWithInput">Runs the commands that change Homebrew, with a standard input and a time limit.</param>
/// <param name="others">Runs every other program.</param>
internal sealed class HomebrewServiceRunner(
    string brew,
    string account,
    IProcessRunner inner,
    Func<ProcessStartInfo, ReadOnlyMemory<byte>, CancellationToken, Task<ProcessOutput>> runWithInput,
    IProcessRunner others) : IProcessRunner
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The command is not one of the setup, or the installation of a formula failed.</exception>
    public async Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(startInfo);
        if (startInfo.FileName != brew)
        {
            return await others.Run(startInfo, forward, cancellationToken).ConfigureAwait(false);
        }

        string[] arguments = [.. startInfo.ArgumentList];
        return arguments switch
        {
            ["list", "--versions"] or ["list", "--formula" or "--cask", "-1"] or ["list", "--formula", "--installed-on-request", "-1"] or ["analytics"]
                or ["outdated", "--quiet"] =>
                await inner.Run(AsService(arguments), forward, cancellationToken).ConfigureAwait(false),
            ["analytics", "off"] => await runWithInput(AsService(arguments), ReadOnlyMemory<byte>.Empty, cancellationToken).ConfigureAwait(false),
            ["install", "--formula", var name] when SystemPackageInstaller.ValidHomebrewName(name) => await Install(name, cancellationToken).ConfigureAwait(false),
            _ => throw new InvalidOperationException("brew does not run with these arguments as the service account."),
        };
    }

    private async Task<ProcessOutput> Install(string name, CancellationToken cancellationToken)
    {
        var output = await runWithInput(
            AsService(["bundle", "install", "--no-upgrade", "--file=-"]), Encoding.UTF8.GetBytes($"brew \"{name}\"\n"), cancellationToken).ConfigureAwait(false);

        // WHY: The output is captured, so the reason, such as a missing sudo grant, would otherwise be lost.
        return output.ExitCode == 0 ? output : throw new InvalidOperationException(PackageReaderSupport.Failed("brew", output.ExitCode, output.StandardError));
    }

    private ProcessStartInfo AsService(string[] arguments)
    {
        ProcessStartInfo startInfo = new("/usr/bin/sudo", ["-k", "-n", "-H", "-u", account, "--", brew, .. arguments])
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            WorkingDirectory = "/",
        };
        startInfo.Environment.Clear();
        startInfo.Environment["PATH"] = "/usr/bin:/bin:/usr/sbin:/sbin";
        startInfo.Environment["LC_ALL"] = "C";
        return startInfo;
    }
}
