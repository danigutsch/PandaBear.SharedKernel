using System.Buffers;
using System.Text;

namespace SharedKernel.IO;

/// <summary>Writes files that hold secrets, such as a decrypted export or a report that names them.</summary>
public static class SecureFile
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Writes text to <paramref name="path"/> readable and writable only by the current user on Unix. The text is
    /// staged in the destination directory and published when complete. Replacing a file resets its Unix permissions.
    /// </summary>
    /// <param name="path">Destination file.</param>
    /// <param name="contents">Text to write as UTF-8 without a byte order mark.</param>
    /// <param name="overwrite">Whether an existing file may be replaced.</param>
    /// <remarks>On Unix, publishing without overwriting requires hard-link support. If subsequent temporary-file cleanup
    /// fails, the exception identifies both the published destination and the temporary name to remove.</remarks>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="contents"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">
    /// The file exists and <paramref name="overwrite"/> is <see langword="false"/>, or it cannot be written, also when access
    /// to it or its directory is denied. When the temporary file cannot be deleted either, the message names it.
    /// </exception>
    public static void WriteAllText(string path, string contents, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(contents);

        WriteAllText(path, contents.AsSpan(), overwrite, CancellationToken.None);
    }

    /// <summary>
    /// Writes text like <see cref="WriteAllText(string, string, bool)"/> and observes a cancellation token before it creates
    /// the temporary file and again before publication. A write canceled before it starts touches no
    /// file; a write canceled later deletes the temporary file. Either way <paramref name="path"/> stays unchanged.
    /// </summary>
    /// <param name="path">Destination file.</param>
    /// <param name="contents">Text to write as UTF-8 without a byte order mark.</param>
    /// <param name="overwrite">Whether an existing file may be replaced.</param>
    /// <param name="ct">Observed before the temporary file is created and before publication.</param>
    /// <remarks>On Unix, publishing without overwriting requires hard-link support. If subsequent temporary-file cleanup
    /// fails, the exception identifies both the published destination and the temporary name to remove.</remarks>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="IOException">
    /// The file exists and <paramref name="overwrite"/> is <see langword="false"/>, or it cannot be written, also when access
    /// to it or its directory is denied. When the temporary file cannot be deleted either, the message names it.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> is canceled.</exception>
    public static void WriteAllText(string path, ReadOnlySpan<char> contents, bool overwrite, CancellationToken ct)
    {
        Write(path, contents, overwrite, static (text, stream) =>
        {
            using var writer = new StreamWriter(stream, Utf8);
            writer.Write(text);
        }, ct);
    }

    /// <summary>Publishes the supplied bytes with owner-only permissions on Unix.</summary>
    /// <param name="path">Destination file in an existing directory.</param>
    /// <param name="contents">Bytes to write verbatim.</param>
    /// <param name="overwrite">Whether an existing file may be replaced.</param>
    /// <param name="ct">Observed before opening the temporary file and before publication.</param>
    /// <remarks>On Unix, publishing without overwriting requires hard-link support. If subsequent temporary-file cleanup
    /// fails, the exception identifies both the published destination and the temporary name to remove.</remarks>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty.</exception>
    /// <exception cref="IOException">Publication or temporary-file cleanup failed, including when overwriting is refused.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> is canceled.</exception>
    public static void WriteAllBytes(string path, ReadOnlySpan<byte> contents, bool overwrite, CancellationToken ct) =>
        Write(path, contents, overwrite, static (bytes, stream) => stream.Write(bytes), ct);

    private static void Write<T>(string path, ReadOnlySpan<T> contents, bool overwrite, ReadOnlySpanAction<T, FileStream> write,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ct.ThrowIfCancellationRequested();

        string fullPath = Path.GetFullPath(path);
        if (!overwrite && File.Exists(fullPath))
        {
            throw new IOException($"Output file '{fullPath}' already exists. Choose another path or allow overwriting.");
        }

        string directory = Path.GetDirectoryName(fullPath)!;
        string temporaryPath = Path.Combine(directory, $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        bool created = false;
        try
        {
            using (FileStream stream = CreateOwnerOnly(temporaryPath))
            {
                created = true;
                write(contents, stream);
            }

            ct.ThrowIfCancellationRequested();
            if (!overwrite && !OperatingSystem.IsWindows())
            {
                UnixHardLink.Create(fullPath, temporaryPath);
            }
            else
            {
                File.Move(temporaryPath, fullPath, overwrite);
                return;
            }
        }
        catch (Exception exception)
        {
            // WHY: Whatever stopped the write, the temporary file it created must not outlive it.
            if (created)
            {
                DeleteTemporary(temporaryPath, fullPath, exception, File.Delete, published: false);
            }

            if (exception is UnauthorizedAccessException)
            {
                throw new IOException($"Output file '{fullPath}' cannot be written because access to it or its directory is denied.", exception);
            }

            throw;
        }

        DeletePublishedTemporary(temporaryPath, fullPath, File.Delete);
    }

    /// <summary>Removes the temporary name after publication, retrying once before reporting both paths.</summary>
    internal static void DeletePublishedTemporary(string temporaryPath, string fullPath, Action<string> delete)
    {
        try
        {
            delete(temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            DeleteTemporary(temporaryPath, fullPath, exception, delete, published: true);
        }
    }

    private static FileStream CreateOwnerOnly(string path)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return new FileStream(path, options);
    }

    // A temporary file that cannot be deleted is reported rather than left behind silently: it can hold the whole vault.
    private static void DeleteTemporary(string temporaryPath, string fullPath, Exception reason, Action<string> delete, bool published)
    {
        try
        {
            delete(temporaryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            string outcome = published ? "was published" : "was not written";
            throw new IOException(
                $"Output file '{fullPath}' {outcome}, and its temporary file '{temporaryPath}' could not be deleted. Delete it by hand.", reason);
        }
    }
}
