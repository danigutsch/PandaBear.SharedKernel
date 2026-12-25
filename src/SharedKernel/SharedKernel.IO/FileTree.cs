using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.IO;

/// <summary>
/// Checks and replaces one installed directory tree, such as an extracted archive, against a SHA-256 pin of its paths,
/// link targets, file contents and execute permissions. The check reads only local files, so a plan can be computed offline.
/// </summary>
public static class FileTree
{
    /// <summary>
    /// Computes the digest of the tree below <paramref name="root"/>. Each entry contributes its forward-slash path
    /// relative to the root and its state, both in UTF-8 and each followed by a zero byte, in ordinal path order. The state
    /// is <c>directory</c>, <c>link</c> and the link target, or <c>file</c> or <c>executable</c> (the owner may execute it;
    /// never on Windows) and the uppercase SHA-256 of the content. Links are recorded, not followed; ownership, other
    /// permissions and times are not part of the digest.
    /// </summary>
    /// <param name="root">The directory that holds the tree.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The digest as 64 uppercase hexadecimal digits.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is null or empty.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="root"/> does not exist.</exception>
    /// <exception cref="IOException">An entry cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<string> Digest(string root, CancellationToken ct) => await Digest(root, [], ct).ConfigureAwait(false);

    /// <summary>
    /// Computes the digest of the tree below <paramref name="root"/> as <see cref="Digest(string, CancellationToken)"/> does,
    /// without the files that a tool writes into its own installation directory, such as a log. A file at an ignored path
    /// contributes nothing; a link or a directory there is recorded as everywhere else.
    /// </summary>
    /// <param name="root">The directory that holds the tree.</param>
    /// <param name="ignoredFiles">The ignored paths, relative to the root, with forward slashes, compared exactly.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The digest as 64 uppercase hexadecimal digits.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="ignoredFiles"/> is null.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="root"/> does not exist.</exception>
    /// <exception cref="IOException">An entry cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<string> Digest(string root, IReadOnlyCollection<string> ignoredFiles, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(ignoredFiles);
        var top = Path.GetFullPath(root);
        var entries = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(top));
        while (pending.TryPop(out var directory))
        {
            foreach (var entry in directory.EnumerateFileSystemInfos())
            {
                ct.ThrowIfCancellationRequested();
                var path = Path.GetRelativePath(top, entry.FullName).Replace(Path.DirectorySeparatorChar, '/');
                if (entry.LinkTarget is { } link)
                {
                    entries.Add(path, "link " + link);
                }
                else if (entry is DirectoryInfo child)
                {
                    entries.Add(path, "directory");
                    pending.Push(child);
                }
                else if (!ignoredFiles.Contains(path, StringComparer.Ordinal))
                {
                    entries.Add(path, await FileState(entry, ct).ConfigureAwait(false));
                }
            }
        }

        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var (path, state) in entries)
        {
            digest.AppendData(Encoding.UTF8.GetBytes(path + "\0" + state + "\0"));
        }

        return Convert.ToHexString(digest.GetHashAndReset());
    }

    private static async Task<string> FileState(FileSystemInfo file, CancellationToken ct)
    {
        var stream = new FileStream(file.FullName, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
        await using (stream.ConfigureAwait(false))
        {
            var kind = !OperatingSystem.IsWindows() && (file.UnixFileMode & UnixFileMode.UserExecute) != 0 ? "executable " : "file ";
            return kind + Convert.ToHexString(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));
        }
    }

    /// <summary>
    /// Reports whether <paramref name="root"/> is a directory whose <see cref="Digest(string, CancellationToken)"/> equals the pin. A missing
    /// directory, a link and a file report <see langword="false"/>.
    /// </summary>
    /// <param name="root">The installed directory.</param>
    /// <param name="sha256">The pinned tree digest as 64 hexadecimal digits.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Whether nothing needs to be installed.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is null or empty, or <paramref name="sha256"/> is not a SHA-256 value.</exception>
    /// <exception cref="IOException">An entry cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<bool> Matches(string root, string sha256, CancellationToken ct) => await Matches(root, sha256, [], ct).ConfigureAwait(false);

    /// <summary>
    /// Reports whether <paramref name="root"/> is a directory whose
    /// <see cref="Digest(string, IReadOnlyCollection{string}, CancellationToken)"/> equals the pin. A missing directory, a
    /// link and a file report <see langword="false"/>.
    /// </summary>
    /// <param name="root">The installed directory.</param>
    /// <param name="sha256">The pinned tree digest as 64 hexadecimal digits.</param>
    /// <param name="ignoredFiles">The ignored paths, relative to the root, with forward slashes, compared exactly.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Whether nothing needs to be installed.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is null or empty, or <paramref name="sha256"/> is not a SHA-256 value.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="ignoredFiles"/> is null.</exception>
    /// <exception cref="IOException">An entry cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<bool> Matches(string root, string sha256, IReadOnlyCollection<string> ignoredFiles, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        _ = Sha256Pin.Parse(sha256);
        ArgumentNullException.ThrowIfNull(ignoredFiles);
        var directory = new DirectoryInfo(root);
        return directory.Exists
            && directory.LinkTarget is null
            && string.Equals(await Digest(root, ignoredFiles, ct).ConfigureAwait(false), sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Populates a private sibling directory, then publishes the completed tree only if the target is still absent.</summary>
    /// <param name="target">Destination in a caller-controlled parent directory.</param>
    /// <param name="populate">Populates and verifies the supplied working directory before it becomes visible at the destination.</param>
    /// <param name="ct">Cancels the operation before publication.</param>
    /// <returns>Whether this invocation published its tree. An occupied target remains untouched.</returns>
    /// <remarks>A persistent per-target lease identifies the working tree. Retrying creation at the same absent target reclaims its previous
    /// contents. A live writer holds the lease exclusively. Unix working directories are created with owner-only permissions.
    /// Lease and target names require one filesystem with atomic exclusive rename support.</remarks>
    /// <exception cref="ArgumentException">The destination is empty or names a filesystem root.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="populate"/> is null.</exception>
    /// <exception cref="IOException">The writer lease is occupied or invalid, or the tree could not be published.</exception>
    /// <exception cref="UnauthorizedAccessException">The caller cannot access the destination or its workspace.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled before publication.</exception>
    public static async Task<bool> CreateIfAbsent(string target, Func<string, CancellationToken, Task> populate, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(target);
        ArgumentNullException.ThrowIfNull(populate);
        ct.ThrowIfCancellationRequested();
        var destination = new DirectoryInfo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(target)));
        var parent = destination.Parent ?? throw new ArgumentException("A directory below a filesystem root is required.", nameof(target));
        if (Path.Exists(destination.FullName))
        {
            return false;
        }

        parent.Create();
        using var lease = DirectoryPublicationLease.Open(parent.FullName, destination.Name);
        if (Path.Exists(destination.FullName))
        {
            return false;
        }

        var stage = lease.CreateDirectory();
        await populate(stage, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return ExclusiveDirectoryMove.TryMove(stage, destination.FullName);
    }

    /// <summary>
    /// Moves the verified directory <paramref name="staged"/> to <paramref name="target"/>. An existing target is first
    /// renamed beside itself and comes back when the move fails. Both paths must be on one volume, so each step is a
    /// rename. A process that ends between the two renames leaves no target, which <see cref="Matches(string, string, CancellationToken)"/> reports, and the
    /// previous tree under its new name. Missing parent directories are created.
    /// </summary>
    /// <param name="staged">The complete new tree, for example the directory <see cref="TarContent.Extract"/> filled.</param>
    /// <param name="target">The installed directory.</param>
    /// <returns>
    /// The path that now holds the previous tree, named after the target with a <c>.previous-</c> suffix, for the caller to
    /// delete or keep; or <see langword="null"/> when there was no previous target.
    /// </returns>
    /// <exception cref="ArgumentException">A path is null or empty.</exception>
    /// <exception cref="DirectoryNotFoundException"><paramref name="staged"/> does not exist.</exception>
    /// <exception cref="IOException">A directory cannot be moved; the previous target is back in place.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static string? Replace(string staged, string target)
    {
        ArgumentException.ThrowIfNullOrEmpty(staged);
        ArgumentException.ThrowIfNullOrEmpty(target);
        var source = Path.GetFullPath(staged);
        if (!Directory.Exists(source))
        {
            throw new DirectoryNotFoundException($"The staged directory does not exist: {source}");
        }

        var destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        string? previous = null;
        if (Directory.Exists(destination) || File.Exists(destination))
        {
            previous = $"{destination}.previous-{Guid.NewGuid():N}";
            Directory.Move(destination, previous);
        }

        try
        {
            Directory.Move(source, destination);
        }
        catch (Exception exception) when (previous is not null && exception is IOException or UnauthorizedAccessException)
        {
            if (!Directory.Exists(destination) && !File.Exists(destination))
            {
                Directory.Move(previous, destination);
            }

            throw;
        }

        return previous;
    }
}
