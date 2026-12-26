using System.Buffers;
using System.Runtime.Versioning;

namespace SharedKernel.IO;

/// <summary>Publishes file contents after a streaming write completes in the destination directory.</summary>
public static class AtomicFile
{
    private const string DefaultTemporaryFilePrefix = ".atomic-";

    /// <summary>Publishes a new file if the destination does not already exist.</summary>
    /// <param name="path">Destination in an existing directory.</param>
    /// <param name="write">Writes and optionally verifies the content. Leave the supplied stream open.</param>
    /// <param name="ct">Cancellation observed during the write and before publication.</param>
    /// <returns>Whether this call published the file.</returns>
    /// <remarks>On Unix, the destination filesystem must support hard links.</remarks>
    /// <exception cref="ArgumentException">The path is invalid.</exception>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="IOException">The file cannot be written or the temporary file cannot be removed.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled before publication.</exception>
    public static async ValueTask<bool> CreateIfAbsent(string path, Func<Stream, CancellationToken, ValueTask> write, CancellationToken ct = default)
        => await Publish(path, write, DefaultTemporaryFilePrefix, overwrite: false, ct).ConfigureAwait(false);

    /// <summary>Publishes a file, replacing any previous contents.</summary>
    /// <param name="path">Destination in an existing directory.</param>
    /// <param name="write">Writes and optionally verifies the content. Leave the supplied stream open.</param>
    /// <param name="ct">Cancellation observed during the write and before publication.</param>
    /// <exception cref="ArgumentException">The path is invalid.</exception>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="IOException">The file cannot be written or the temporary file cannot be removed.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled before publication.</exception>
    public static async ValueTask Replace(string path, Func<Stream, CancellationToken, ValueTask> write, CancellationToken ct)
        => await Replace(path, DefaultTemporaryFilePrefix, write, ct).ConfigureAwait(false);

    /// <summary>
    /// Publishes a file, replacing any previous contents, from bytes already in memory; for a caller that cannot await, such
    /// as a synchronous save.
    /// </summary>
    /// <param name="path">Destination in an existing directory.</param>
    /// <param name="content">The complete content.</param>
    /// <exception cref="ArgumentException">The path is invalid.</exception>
    /// <exception cref="IOException">The file cannot be written or the temporary file cannot be removed.</exception>
    /// <exception cref="UnauthorizedAccessException">The destination or its directory cannot be written.</exception>
    public static void Replace(string path, ReadOnlySpan<byte> content) =>
        Replace(path, content, OpenTemporaryForContent, static (bytes, stream) => stream.Write(bytes));

    /// <summary>
    /// Publishes a file with exactly the given permissions, whatever the umask and whatever a replaced file had. The content is written while
    /// only the current user can read it, and it is flushed to disk before the name changes. A symbolic link at the destination is
    /// replaced itself, not followed.
    /// </summary>
    /// <param name="path">Destination in an existing directory.</param>
    /// <param name="content">The complete content.</param>
    /// <param name="mode">The permissions of the published file.</param>
    /// <exception cref="ArgumentException">The path is invalid.</exception>
    /// <exception cref="IOException">The file cannot be written or the temporary file cannot be removed.</exception>
    /// <exception cref="UnauthorizedAccessException">The destination or its directory cannot be written.</exception>
    [UnsupportedOSPlatform("windows")]
    public static void Replace(string path, ReadOnlySpan<byte> content, UnixFileMode mode) =>
        Replace(path, content, static temporary => new FileStream(temporary, SecureFile.OwnerOnlyOptions()), (bytes, stream) =>
        {
            stream.Write(bytes);
            File.SetUnixFileMode(stream.SafeFileHandle, mode);
            stream.Flush(flushToDisk: true);
        });

    private static FileStream OpenTemporaryForContent(string temporary) => OpenTemporary(temporary, FileOptions.None);

    private static void Replace(string path, ReadOnlySpan<byte> content, Func<string, FileStream> open, ReadOnlySpanAction<byte, FileStream> write)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var destination = Path.GetFullPath(path);
        var temporary = TemporaryPath(destination, DefaultTemporaryFilePrefix);
        var created = false;
        try
        {
            using (var stream = open(temporary))
            {
                created = true;
                write(content, stream);
            }

            MoveReplacement(temporary, destination, CancellationToken.None);
            created = false;
        }
        finally
        {
            if (created)
            {
                File.Delete(temporary);
            }
        }
    }

    /// <summary>Publishes a replacement using a temporary name that callers can exclude from file inventory.</summary>
    /// <param name="path">Destination in an existing directory.</param>
    /// <param name="temporaryFilePrefix">
    /// A nonempty file name prefix containing only ASCII letters, digits, dots, hyphens, or underscores.
    /// The writer appends a 32-digit hexadecimal identifier and <c>.tmp</c>.
    /// </param>
    /// <param name="write">Writes and optionally verifies the content. Leave the supplied stream open.</param>
    /// <param name="ct">Cancellation observed during the write and before publication.</param>
    /// <exception cref="ArgumentException">The path or temporary file prefix is invalid.</exception>
    /// <exception cref="ArgumentNullException">The writer is null.</exception>
    /// <exception cref="IOException">The file cannot be written or the temporary file cannot be removed.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled before publication.</exception>
    public static async ValueTask Replace(
        string path,
        string temporaryFilePrefix,
        Func<Stream, CancellationToken, ValueTask> write,
        CancellationToken ct)
    {
        if (string.IsNullOrEmpty(temporaryFilePrefix) ||
            temporaryFilePrefix.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_')))
        {
            throw new ArgumentException("The temporary file prefix must contain only ASCII letters, digits, dots, hyphens, or underscores.", nameof(temporaryFilePrefix));
        }

        await Publish(path, write, temporaryFilePrefix, overwrite: true, ct).ConfigureAwait(false);
    }

    private static async ValueTask<bool> Publish(
        string path, Func<Stream, CancellationToken, ValueTask> write, string temporaryFilePrefix, bool overwrite, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentNullException.ThrowIfNull(write);
        ct.ThrowIfCancellationRequested();

        var destination = Path.GetFullPath(path);
        if (!overwrite && File.Exists(destination))
        {
            return false;
        }

        var temporary = TemporaryPath(destination, temporaryFilePrefix);
        var created = false;
        try
        {
            var stream = OpenTemporary(temporary, FileOptions.Asynchronous);
            created = true;
            await using (stream.ConfigureAwait(false))
            {
                await write(stream, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();
            try
            {
                if (overwrite)
                {
                    MoveReplacement(temporary, destination, ct);
                }
                else if (!OperatingSystem.IsWindows())
                {
                    // WORKAROUND: Unix File.Move can race between its existence check and rename.
                    UnixHardLink.Create(destination, temporary);
                    return true;
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            catch (IOException) when (!overwrite && File.Exists(destination))
            {
                return false;
            }

            created = false;
            return true;
        }
        finally
        {
            if (created)
            {
                File.Delete(temporary);
            }
        }
    }

    private static string TemporaryPath(string destination, string temporaryFilePrefix) =>
        Path.Combine(Path.GetDirectoryName(destination)!, $"{temporaryFilePrefix}{Guid.NewGuid():N}.tmp");

    private static FileStream OpenTemporary(string temporary, FileOptions options) => new(temporary, new FileStreamOptions
    {
        Mode = FileMode.CreateNew,
        Access = FileAccess.Write,
        Share = FileShare.None,
        Options = options,
    });

    private static void MoveReplacement(string temporary, string destination, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                // WHY: Preserve replacement with a delete-sharing reader already open.
                File.Replace(temporary, destination, destinationBackupFileName: null);
                return;
            }
            catch (FileNotFoundException)
            {
                // WHY: The destination did not exist or disappeared before replacement.
                ct.ThrowIfCancellationRequested();
            }
        }

        File.Move(temporary, destination, overwrite: true);
    }
}
