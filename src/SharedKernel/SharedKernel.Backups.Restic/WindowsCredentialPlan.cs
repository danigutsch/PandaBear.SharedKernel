using System.Security.Cryptography;

namespace SharedKernel.Backups.Restic;

/// <summary>Compares the credential file of the scheduled backup with the vault, and writes it on request.</summary>
/// <param name="task">The declaration.</param>
/// <param name="vault">The vault.</param>
/// <param name="file">The credential file.</param>
internal sealed class WindowsCredentialPlan(WindowsTaskDeclaration task, WslVault vault, WindowsCredentialFile file)
{
    /// <summary>Reports whether the file differs, or writes it.</summary>
    /// <param name="apply">Whether to write a file that differs.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">The vault has no usable password, or a file or a directory is not trusted. No message holds a secret.</exception>
    /// <exception cref="IOException">A file cannot be read or written.</exception>
    public async Task<IReadOnlyList<BackupFinding>> Run(bool apply, CancellationToken cancellationToken)
    {
        var credentials = await vault.Read(cancellationToken).ConfigureAwait(false);
        var content = credentials.Encode();
        try
        {
            await RequireAccepted(content, cancellationToken).ConfigureAwait(false);
            if (await file.Difference(credentials, cancellationToken).ConfigureAwait(false) is not { } difference)
            {
                return [Found(BackupVerdict.Passed, $"{task.CredentialFile} holds the credentials of the vault.")];
            }

            if (!apply)
            {
                return [Found(BackupVerdict.Pending, $"Write {task.CredentialFile}: {difference}.")];
            }

            await file.Publish(credentials, content, cancellationToken).ConfigureAwait(false);
            return [Found(BackupVerdict.Passed, $"{task.CredentialFile} now holds the credentials of the vault. Before: {difference}.")];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(content);
        }
    }

    /// <summary>Checks that the job accepts a content, so that a file that it refuses is never written.</summary>
    private async Task RequireAccepted(byte[] content, CancellationToken cancellationToken)
    {
        using MemoryStream stream = new(content, writable: false);
        _ = await WindowsJob.ReadCredentials(stream, task.CredentialFile, task.Repository, task.Account, cancellationToken).ConfigureAwait(false);
    }

    private BackupFinding Found(BackupVerdict verdict, string message) => new(task.Name, verdict, message);
}
