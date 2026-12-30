using System.Runtime.Versioning;
using System.Security.Principal;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>The credential file of the scheduled backup, whose passwords come from the vault that <see cref="WindowsTaskDeclaration.Vault"/> declares.</summary>
public static class WindowsBackupCredentials
{
    /// <summary>Compares the credential file with the vault, or writes it so that only the current account can read it.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="apply">Whether to write a file that differs.</param>
    /// <param name="runner">Runs <c>wsl.exe</c>. It must have a time limit, because a distribution can fail to start.</param>
    /// <param name="cancellationToken">Cancels the run. A write that has started is completed.</param>
    /// <returns>One finding: passed, or pending when the file must be written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The declaration has no vault, the vault is locked or has no usable password, or a file or directory is not trusted. No message holds a
    /// password, the name of an item, or the output of a program.
    /// </exception>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    [SupportedOSPlatform("windows")]
    public static async Task<IReadOnlyList<BackupFinding>> Run(
        WindowsTaskDeclaration declaration, bool apply, IProcessRunner runner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(declaration);
        ArgumentNullException.ThrowIfNull(runner);
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User ?? throw new InvalidOperationException("The current account has no security identifier.");
        return await Plan(declaration, sid.Value, Environment.SystemDirectory, runner, new WindowsFileSystem(), new PrivateFiles(sid))
            .Run(apply, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Builds the plan of a declaration for an account.</summary>
    /// <exception cref="InvalidOperationException">The declaration has no vault, or a path that still starts with <c>~</c>.</exception>
    internal static WindowsCredentialPlan Plan(
        WindowsTaskDeclaration declaration, string sid, string systemDirectory, IProcessRunner runner, IWindowsFileSystem system, IPrivateFiles files)
    {
        declaration.RequireAbsolutePaths();
        var vault = declaration.Vault ?? throw new InvalidOperationException($"{BackupsConfiguration.RelativePath} has no windowsTask.vault section.");
        return new WindowsCredentialPlan(
            declaration, new WslVault(declaration, vault, systemDirectory, runner), new WindowsCredentialFile(declaration, system, files, sid));
    }
}
