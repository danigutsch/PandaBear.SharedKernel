using System.Security.Cryptography;

namespace SharedKernel.Backups.Restic;

/// <summary>Decides which files of the scheduled backup are trusted. A file counts only when its access rules and its digest are right.</summary>
/// <param name="system">The file system.</param>
/// <param name="account">The security identifier of the current account.</param>
internal sealed class ProtectedFiles(IWindowsFileSystem system, string account) : IWindowsFiles
{
    /// <inheritdoc />
    public async Task<bool> IsInstalled(ApprovedFile file, CancellationToken cancellationToken)
    {
        var directory = WindowsPath.Directory(file.Path);
        if (!system.DirectoryExists(directory))
        {
            return false;
        }

        RequireProtected(directory);
        using var stream = system.Open(file.Path, out var access);
        if (stream is null)
        {
            return false;
        }

        RequireProtected(file, access);
        return await HasDigest(stream, file, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Publish(ApprovedFile file, ReadOnlySpan<byte> content)
    {
        var directory = WindowsPath.Directory(file.Path);
        if (!system.DirectoryExists(directory))
        {
            system.CreateDirectory(directory);
        }

        RequireProtected(directory);
        system.Write(file.Path, content);
    }

    /// <inheritdoc />
    public async Task<Stream> Hold(ApprovedFile file, CancellationToken cancellationToken)
    {
        RequireProtected(WindowsPath.Directory(file.Path));
        var stream = system.Open(file.Path, out var access) ?? throw new InvalidOperationException($"{file.Path} is not installed.");
        try
        {
            RequireProtected(file, access);
            if (!await HasDigest(stream, file, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException($"{file.Path} does not have its approved SHA-256.");
            }

            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc />
    public Stream OpenPrivate(string path)
    {
        var stream = system.Open(path, out var access) ?? throw new InvalidOperationException($"{path} does not exist.");
        if (access?.IsPrivateTo(account) == true)
        {
            return stream;
        }

        stream.Dispose();
        throw new InvalidOperationException($"{path} must belong to the account of the task and give access to no other account.");
    }

    /// <inheritdoc />
    public bool IsOnLocalDrive(string path) => system.IsOnLocalDrive(path);

    private static void RequireProtected(ApprovedFile file, AccessList? access)
    {
        if (access?.IsWritableOnlyByAdministrators != true)
        {
            throw new InvalidOperationException($"{file.Path} must belong to the administrators, and no other account may change it.");
        }
    }

    private static async Task<bool> HasDigest(Stream stream, ApprovedFile file, CancellationToken cancellationToken)
    {
        var digest = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(digest).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    private void RequireProtected(string directory)
    {
        foreach (var parent in WindowsPath.Parents(directory))
        {
            if (!system.DirectoryAccess(parent).KeepsDirectories)
            {
                throw new InvalidOperationException($"Another account than the administrators can move or replace the directories in {parent}.");
            }
        }

        if (!system.DirectoryAccess(directory).IsWritableOnlyByAdministrators)
        {
            throw new InvalidOperationException($"{directory} must belong to the administrators, and no other account may change it.");
        }
    }
}
