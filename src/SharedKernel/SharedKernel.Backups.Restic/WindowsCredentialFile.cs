namespace SharedKernel.Backups.Restic;

/// <summary>The credential file of the scheduled backup, which only the account of the task can read.</summary>
/// <param name="task">The declaration.</param>
/// <param name="system">Reads files and their access rules.</param>
/// <param name="files">Writes private files.</param>
/// <param name="account">The security identifier of the current account.</param>
internal sealed class WindowsCredentialFile(WindowsTaskDeclaration task, IWindowsFileSystem system, IPrivateFiles files, string account)
{
    private readonly string _path = task.CredentialFile;
    private readonly string _pending = Companion(task.CredentialFile, "pending");
    private readonly string _lock = Companion(task.CredentialFile, "lock");

    /// <summary>Returns the files next to a credential file that exist while it is written, or after an interrupted run. The backup leaves them out.</summary>
    public static IReadOnlyList<string> Companions(string path) => [Companion(path, "pending"), Companion(path, "lock")];

    /// <summary>Returns why the file must be written, or <see langword="null"/> when the job reads exactly these credentials from it.</summary>
    /// <exception cref="InvalidOperationException">A part of the path is a link, or a file of another account is in the place of the temporary file.</exception>
    /// <exception cref="IOException">A file cannot be read.</exception>
    public async Task<string?> Difference(RepositoryCredentials credentials, CancellationToken cancellationToken)
    {
        if (!HasDirectory())
        {
            return "its directory does not exist";
        }

        if (HasPending())
        {
            return "an interrupted run left a temporary file";
        }

        var stream = Open(_path, out var access);
        if (stream is null)
        {
            return "it does not exist";
        }

        await using var scope = stream.ConfigureAwait(false);
        if (!access!.IsPrivateTo(account))
        {
            return "another account owns it or has access to it";
        }

        return await ReadCurrent(stream, cancellationToken).ConfigureAwait(false) == credentials ? null : "it does not hold the credentials of the vault";
    }

    /// <summary>Writes the file and reads it back. The previous file stays in place until the new one is complete.</summary>
    /// <param name="credentials">The credentials.</param>
    /// <param name="content">The content with the credentials, which the job accepts.</param>
    /// <param name="cancellationToken">Cancels the comparison before and after the write, and never the write.</param>
    /// <exception cref="InvalidOperationException">Another run writes the file, or the result is not as expected.</exception>
    /// <exception cref="IOException">A file cannot be written.</exception>
    public async Task Publish(RepositoryCredentials credentials, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        if (!HasDirectory())
        {
            files.CreateDirectory(WindowsPath.Directory(_path));

            // WHY: Another program can have put a link there in the meantime.
            _ = HasDirectory();
        }

        using var held = Lock();
        if (HasPending())
        {
            files.Delete(_pending);
        }

        if (await Difference(credentials, cancellationToken).ConfigureAwait(false) is null)
        {
            // WHY: Another run can have written the file since the comparison, or only the temporary file was left.
            return;
        }

        files.Create(_pending, content.Span);
        try
        {
            files.Replace(_pending, _path);
        }
        catch
        {
            files.Delete(_pending);
            throw;
        }

        if (await Difference(credentials, cancellationToken).ConfigureAwait(false) is { } problem)
        {
            throw new InvalidOperationException($"{_path} was written, but {problem}.");
        }
    }

    private static string Companion(string path, string purpose) =>
        WindowsPath.Join(WindowsPath.Directory(path).TrimEnd('\\'), $".{path[(path.LastIndexOf('\\', StringComparison.Ordinal) + 1)..]}.backups-{purpose}");

    private static void RefuseLink(string path, AccessList? access)
    {
        if (access?.IsLink == true)
        {
            throw new InvalidOperationException($"{path} is a link, so it does not show where the passwords are written.");
        }
    }

    /// <summary>Checks every directory above the file, and reports whether the last one exists.</summary>
    private bool HasDirectory()
    {
        if (!system.IsOnFixedDrive(_path))
        {
            // WHY: The access rules of a removable or network drive do not come from this computer.
            throw new InvalidOperationException($"{_path} must be on a fixed local drive.");
        }

        var last = WindowsPath.Directory(_path);
        foreach (var directory in WindowsPath.Parents(_path))
        {
            if (!system.DirectoryExists(directory))
            {
                return directory == last ? false : throw new InvalidOperationException($"{directory} does not exist. Create it first.");
            }

            RefuseLink(directory, system.DirectoryAccess(directory));
        }

        return true;
    }

    private bool HasPending() => IsOwn(_pending);

    /// <summary>Reports whether a file that only this class creates exists.</summary>
    /// <exception cref="InvalidOperationException">Another account owns the file or has access to it, so this class did not create it.</exception>
    private bool IsOwn(string path)
    {
        using var stream = Open(path, out var access);
        return stream is not null && (access!.IsPrivateTo(account)
            ? true
            : throw new InvalidOperationException($"{path} is in the way: another account owns it or has access to it. Review it and delete it."));
    }

    private Stream? Open(string path, out AccessList? access)
    {
        if (system.DirectoryExists(path))
        {
            throw new InvalidOperationException($"{path} is a directory, not a file.");
        }

        var stream = system.Open(path, out access);
        try
        {
            RefuseLink(path, access);
            return stream;
        }
        catch
        {
            stream?.Dispose();
            throw;
        }
    }

    private IDisposable Lock()
    {
        try
        {
            _ = IsOwn(_lock);
            return files.Lock(_lock);
        }
        catch (IOException exception)
        {
            throw new InvalidOperationException($"{_lock} cannot be opened. Another run can be writing the credentials; try again when it has ended.", exception);
        }
    }

    /// <summary>Returns the credentials that the job reads from the file, or <see langword="null"/> when it refuses them.</summary>
    private async Task<RepositoryCredentials?> ReadCurrent(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            return await WindowsJob.ReadCredentials(stream, _path, task.Repository, task.Account, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // WHY: The job refuses such a file, so it must be written again. That it is private was checked before.
            return null;
        }
    }
}
