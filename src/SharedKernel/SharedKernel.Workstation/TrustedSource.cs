using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads a file that root installs. Only the running account or root may be able to change it, or a directory from the root of the repository
/// down to it, because any other account could otherwise decide what root installs.
/// </summary>
[SupportedOSPlatform("linux")]
internal static class TrustedSource
{
    private const int MaxBytes = 64 * 1024;
    private const uint Root = 0;

    /// <summary>Reads the file through directories that stay open, without following a link.</summary>
    /// <param name="root">The absolute root of the repository, without links in its path.</param>
    /// <param name="file">The file below the root.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">Another account can change the file or a directory, or the file is too large.</exception>
    /// <exception cref="IOException">The file or a directory is a link or cannot be read.</exception>
    public static async Task<ReadOnlyMemory<byte>> Read(string root, RepositoryPath file, CancellationToken cancellationToken) =>
        await Read(root, file, "installs", MaxBytes, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException($"{file.Value} is larger than 64 KiB.");

    /// <summary>Reads a file that decides what root does, like <see cref="Read(string, RepositoryPath, CancellationToken)"/>.</summary>
    /// <param name="root">The absolute root of the repository, without links in its path.</param>
    /// <param name="file">The file below the root.</param>
    /// <param name="use">What root does with the file, for the message.</param>
    /// <param name="limit">The largest size in bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when the file is larger.</returns>
    /// <exception cref="InvalidOperationException">Another account can change the file or a directory.</exception>
    /// <exception cref="IOException">The file or a directory is a link, does not exist, or cannot be read.</exception>
    public static async Task<byte[]?> Read(string root, RepositoryPath file, string use, int limit, CancellationToken cancellationToken)
    {
        var names = file.Value.Split('/');
        var directory = LinuxHeldDirectory.Open(root);
        try
        {
            Require(directory.ReadStatus(), "the root of the repository", use, file.Value);
            foreach (var name in names[..^1])
            {
                var child = directory.OpenChild(name) ?? throw new IOException($"The directory {name} of {file.Value} does not exist.");
                directory.Dispose();
                directory = child;
                Require(directory.ReadStatus(), name, use, file.Value);
            }

            using var handle = LinuxRegularFile.OpenRead(directory.PathOf(names[^1]));
            Require(UnixFileStatus.Read(handle), file.Value, use, file.Value);
            FileStream stream = new(handle, FileAccess.Read, bufferSize: 0);
            await using (stream.ConfigureAwait(false))
            {
                return await BoundedReader.ReadToEnd(stream, limit, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            directory.Dispose();
        }
    }

    private static void Require(UnixFileStatus status, string name, string use, string file)
    {
        if ((!status.IsOwnedByCurrentUser && status.Owner != Root) || (status.Mode & HomeFileModes.WritableByOthers) != 0)
        {
            throw new InvalidOperationException(
                $"Root {use} {file}, so {name} must belong to the running account or root, and neither its group nor others may write to it.");
        }
    }
}
