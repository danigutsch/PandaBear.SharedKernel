namespace SharedKernel.IO;

/// <summary>
/// Keeps a directory to one owner at a time: an exclusive lock on the marker file <see cref="MarkerName"/> in the directory, held
/// until the claim is disposed. The operating system releases the lock when the owning process ends, however it ends, so a marker
/// file that is left behind never blocks the next claim. The marker file stays in the directory and stays empty; only the lock on
/// it means that the directory is claimed.
/// </summary>
/// <remarks>
/// The lock binds the programs that claim the directory through this type. On Unix it is advisory: a program that does not ask
/// for the claim can still use the directory.
/// </remarks>
public sealed class DirectoryClaim : IDisposable
{
    /// <summary>The name of the marker file in a claimed directory.</summary>
    public const string MarkerName = ".directory-claim";

    private readonly FileStream _marker;

    private DirectoryClaim(string directory, FileStream marker)
    {
        DirectoryPath = directory;
        _marker = marker;
    }

    /// <summary>Gets the full path of the claimed directory.</summary>
    public string DirectoryPath { get; }

    /// <summary>Claims an existing directory until the returned claim is disposed.</summary>
    /// <param name="directory">The directory, as an absolute or relative path. The marker file is created in it when it is missing.</param>
    /// <returns>The claim. Dispose it to free the directory.</returns>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is empty.</exception>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist. It is not created.</exception>
    /// <exception cref="IOException">
    /// Another owner, in this process or in another one, holds the directory, or the file system does not enforce the lock. The
    /// message names the directory.
    /// </exception>
    /// <exception cref="UnauthorizedAccessException">The marker file cannot be created or opened for writing.</exception>
    public static DirectoryClaim Acquire(string directory) => Acquire(directory, Open);

    /// <summary>Claims a directory and checks the lock with a second open of the marker file, which must fail.</summary>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is empty.</exception>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    /// <exception cref="IOException">Another owner holds the directory, or the second open succeeded.</exception>
    internal static DirectoryClaim Acquire(string directory, Func<string, FileStream> openAgain)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        var full = Path.GetFullPath(directory);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException($"The directory {full} does not exist, so it cannot be claimed.");
        }

        var path = Path.Join(full, MarkerName);
        FileStream marker;
        try
        {
            marker = Open(path);
        }
        catch (IOException exception)
        {
            throw new IOException($"The directory {full} is claimed by another owner: its marker file {MarkerName} is locked.", exception);
        }

        try
        {
            openAgain(path).Dispose();
        }
        catch (IOException)
        {
            return new DirectoryClaim(full, marker);
        }

        marker.Dispose();
        throw new IOException(
            $"The directory {full} cannot be claimed: its file system does not enforce file locks, or file locking is disabled for this process.");
    }

    /// <summary>Frees the directory. The marker file stays.</summary>
    public void Dispose() => _marker.Dispose();

    // WHY: The marker file is never deleted. Deleting it would let one owner lock the deleted file while the next one locks a new file of the same name.
    private static FileStream Open(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.OpenOrCreate,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            BufferSize = 0,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return new FileStream(path, options);
    }
}
