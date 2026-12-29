using System.Diagnostics;
using System.Globalization;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads the passwords of the scheduled backup with a program in a distribution of the Windows Subsystem for Linux.</summary>
/// <param name="task">The declaration with the repository and the account.</param>
/// <param name="vault">The declaration of the vault.</param>
/// <param name="systemDirectory">The system directory of Windows, which holds <c>wsl.exe</c>.</param>
/// <param name="runner">Runs <c>wsl.exe</c> with a time limit.</param>
internal sealed class WslVault(WindowsTaskDeclaration task, WindowsVaultDeclaration vault, string systemDirectory, IProcessRunner runner)
{
    /// <summary>Returns the credentials for the declared repository and account.</summary>
    /// <exception cref="InvalidOperationException">The distribution or the vault cannot be used, or a password is not one that the job accepts. The message holds no output.</exception>
    public async Task<RepositoryCredentials> Read(CancellationToken cancellationToken)
    {
        if (!uint.TryParse(await Query(["/usr/bin/id", "-u"], cancellationToken).ConfigureAwait(false), NumberStyles.None, CultureInfo.InvariantCulture, out var user) || user == 0)
        {
            throw new InvalidOperationException("The default user of the WSL distribution must be an account other than root, whose vault is unlocked.");
        }

        var program = await Program(cancellationToken).ConfigureAwait(false);

        // WHY: --exec reads no profile of a shell, and rbw starts its agent through the PATH. WSL can also add directories of Windows to the PATH.
        string[] command = ["/usr/bin/env", $"PATH={program[..Math.Max(program.LastIndexOf('/', StringComparison.Ordinal), 1)]}:/usr/local/bin:/usr/bin:/bin", program];
        VaultReader reader = new(
            vault.AccountPasswordField, vault.RepositoryPasswordField, async (arguments, token) => await Run([.. command, .. arguments], token).ConfigureAwait(false));
        FleetRepository repository = new(BackupRules.Endpoint(task.Repository)!, task.Account, vault.AccountPasswordItem, vault.RepositoryPasswordItem);
        var credentials = await reader.Read(repository, cancellationToken).ConfigureAwait(false);
        return IsPassword(credentials.Password) && IsPassword(credentials.AccountPassword!)
            ? credentials
            : throw new InvalidOperationException("A password of the vault has a space, a quote, a backslash, or a character that is not printable ASCII. Change the password.");
    }

    private static bool IsPassword(string value) => value.All(static character => character is >= '!' and <= '~' and not ('\'' or '"' or '\\'));

    private async Task<string> Program(CancellationToken cancellationToken)
    {
        if (vault.Program[0] != '~')
        {
            return vault.Program;
        }

        var home = await Query(["/usr/bin/printenv", "HOME"], cancellationToken).ConfigureAwait(false);
        return WindowsVaultDeclaration.IsProgram(home) && home[0] == '/'
            ? BackupRules.ResolveHome(vault.Program, home)
            : throw new InvalidOperationException("The home directory of the user in the WSL distribution is not a usable path.");
    }

    private async Task<string> Query(string[] command, CancellationToken cancellationToken)
    {
        var output = await Run(command, cancellationToken).ConfigureAwait(false);
        return output.ExitCode == 0
            ? output.StandardOutput.TrimEnd('\r', '\n')
            : throw new InvalidOperationException("The WSL distribution of the vault cannot be used. Check its name and that it starts.");
    }

    private async Task<ProcessOutput> Run(string[] command, CancellationToken cancellationToken)
    {
        // WHY: The path is that of Windows. A program of the same name that the PATH finds first would get to know the passwords.
        ProcessStartInfo startInfo = new(WindowsPath.Join(systemDirectory, "wsl.exe"), ["--distribution", vault.Distribution, "--exec", .. command])
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        // WHY: WSLENV names Windows variables that wsl.exe hands to the Linux program, which could move the configuration of the vault.
        startInfo.Environment.Remove("WSLENV");
        try
        {
            return await runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("The WSL distribution or the vault program did not answer in time.");
        }
    }
}
