using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Workstation.Tool;

/// <summary>Opens the declared password vault of the account for the commands that read documents.</summary>
internal static class VaultPrograms
{
    /// <summary>The exit code of a command that changed nothing because the vault is locked.</summary>
    private const int Locked = 3;

    /// <summary>Returns the exit code for a refusal or a host failure.</summary>
    /// <param name="exception">What ended the command.</param>
    public static int ExitCode(Exception exception) => exception is VaultLockedException ? Locked : ToolExitCodes.NoResult;

    /// <summary>Reads the configuration of the vault, and returns what reads its items.</summary>
    /// <param name="root">The root of the repository, with its links resolved.</param>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The configuration is missing, not valid, or one that another account can change.</exception>
    public static async Task<VaultClient> Open(string root, ToolHost host, CancellationToken cancellationToken) => new(
        await VaultConfiguration.ReadTrusted(root, cancellationToken).ConfigureAwait(false), host.Workstation.Home, host.Workstation.IsWindows ? Environment.SystemDirectory : null, host.VaultRunner);
}
