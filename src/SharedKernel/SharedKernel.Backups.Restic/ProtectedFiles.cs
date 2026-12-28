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
        RequireParents(directory);
        if (!system.DirectoryExists(directory))
        {
            return false;
        }

        RequireDirectory(directory);
        using var stream = system.Open(file.Path, out var access);
        if (stream is null)
        {
            return false;
        }

        RequireFile(file.Path, access);
        return await HasDigest(stream, file, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Publish(ApprovedFile file, ReadOnlySpan<byte> content)
    {
        PrepareDirectory(WindowsPath.Directory(file.Path), isPrivate: false);
        system.Write(file.Path, content);
    }

    /// <inheritdoc />
    public async Task<Stream> Hold(ApprovedFile file, CancellationToken cancellationToken)
    {
        var stream = Open(file.Path);
        try
        {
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
    public void RequireProtected(string path)
    {
        if (!WindowsPath.IsAbsolute(path))
        {
            throw new InvalidOperationException("The program has no absolute path on a drive.");
        }

        using var stream = Open(path);
    }

    /// <inheritdoc />
    public void PreparePrivateDirectory(string path)
    {
        if (!PrepareDirectory(path, isPrivate: true).IsPrivateToAdministrators)
        {
            throw new InvalidOperationException($"{path} must belong to the administrators, and no other account may have access to it.");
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
        throw new InvalidOperationException($"{path} must belong to the account of the task, give access to no other account, and not be a link.");
    }

    /// <inheritdoc />
    public Stream CreateReport(string path)
    {
        PrepareDirectory(WindowsPath.Directory(path), isPrivate: false);
        return system.Create(path, account);
    }

    /// <inheritdoc />
    public void Prune(string directory, string pattern, int keep)
    {
        RequireDirectory(directory);
        system.Prune(directory, pattern, keep);
    }

    /// <inheritdoc />
    public bool IsOnFixedDrive(string path) => system.IsOnFixedDrive(path);

    private static void RequireFile(string path, AccessList? access)
    {
        RefuseLink(path, access);
        if (access?.IsWritableOnlyByAdministrators != true)
        {
            throw new InvalidOperationException($"{path} must belong to the administrators, and no other account may change it.");
        }
    }

    private static void RefuseLink(string path, AccessList? access)
    {
        if (access?.IsLink == true)
        {
            throw new InvalidOperationException($"{path} is a link, so another account can decide where it leads.");
        }
    }

    private static async Task<bool> HasDigest(Stream stream, ApprovedFile file, CancellationToken cancellationToken)
    {
        var digest = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(digest).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Opens a file after the checks of every directory above it and of the file itself.</summary>
    private Stream Open(string path)
    {
        var directory = WindowsPath.Directory(path);
        RequireParents(directory);
        RequireDirectory(directory);
        var stream = system.Open(path, out var access) ?? throw new InvalidOperationException($"{path} is not installed.");
        try
        {
            RequireFile(path, access);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private AccessList PrepareDirectory(string path, bool isPrivate)
    {
        RequireParents(path);
        if (!system.DirectoryExists(path))
        {
            system.CreateDirectory(path, isPrivate);
        }

        // WHY: This check comes after the creation, because another program can have put something else there in the meantime.
        return RequireDirectory(path);
    }

    private void RequireParents(string directory)
    {
        if (!system.IsOnFixedDrive(directory))
        {
            // WHY: The access rules of a removable or network drive do not come from this computer.
            throw new InvalidOperationException($"{directory} must be on a fixed local drive.");
        }

        foreach (var parent in WindowsPath.Parents(directory))
        {
            if (!system.DirectoryExists(parent))
            {
                throw new InvalidOperationException($"{parent} does not exist. Create it first.");
            }

            var access = system.DirectoryAccess(parent);
            RefuseLink(parent, access);
            if (!access.KeepsDirectories)
            {
                throw new InvalidOperationException($"Another account than the administrators can move or replace the directories in {parent}.");
            }
        }
    }

    private AccessList RequireDirectory(string directory)
    {
        var access = system.DirectoryAccess(directory);
        RefuseLink(directory, access);
        if (!access.IsWritableOnlyByAdministrators)
        {
            throw new InvalidOperationException($"{directory} must belong to the administrators, and no other account may change it.");
        }

        return access;
    }
}
