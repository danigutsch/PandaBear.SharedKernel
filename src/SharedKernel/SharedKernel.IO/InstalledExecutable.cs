using System.Security.Cryptography;

namespace SharedKernel.IO;

/// <summary>
/// Checks and replaces one installed executable against the SHA-256 pin of its installed bytes. The check reads only the
/// local file, so a plan can be computed offline; the replacement refuses content that does not match the pin.
/// </summary>
public static class InstalledExecutable
{
    /// <summary>
    /// Reports whether <paramref name="path"/> is a regular file with the pinned content that its owner may execute. A
    /// missing file, a link, a directory, a file without the owner's execute permission and different bytes all report
    /// <see langword="false"/>. Windows has no execute permission to check.
    /// </summary>
    /// <param name="path">The installed file.</param>
    /// <param name="sha256">The pinned digest of the installed bytes as 64 hexadecimal digits.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>Whether nothing needs to be installed.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is null or empty, or <paramref name="sha256"/> is not a SHA-256 value.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<bool> Matches(string path, string sha256, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var expected = Sha256Pin.Parse(sha256);
        var file = new FileInfo(path);
        if (!file.Exists || file.LinkTarget is not null
            || (!OperatingSystem.IsWindows() && (file.UnixFileMode & UnixFileMode.UserExecute) == 0))
        {
            return false;
        }

        var stream = new FileStream(path, new FileStreamOptions { Options = FileOptions.Asynchronous | FileOptions.SequentialScan });
        await using (stream.ConfigureAwait(false))
        {
            var actual = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
            return actual.AsSpan().SequenceEqual(expected);
        }
    }

    /// <summary>
    /// Publishes <paramref name="content"/> at <paramref name="path"/> with <paramref name="mode"/> after checking it
    /// against the pin. The content and the mode are written to a temporary file in the same directory, which then
    /// replaces the destination in one step, so an interrupted call leaves the previous file or none. A link at the
    /// destination is replaced, not followed. Missing parent directories are created. Windows ignores the mode.
    /// </summary>
    /// <param name="path">The installed file.</param>
    /// <param name="content">The bytes to install.</param>
    /// <param name="sha256">The pinned digest of the installed bytes as 64 hexadecimal digits.</param>
    /// <param name="mode">The permissions of the installed file; the owner must be able to read and execute it.</param>
    /// <param name="ct">Cancels the write before the file is published.</param>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> is null or empty, <paramref name="sha256"/> is not a SHA-256 value, or <paramref name="mode"/>
    /// does not let the owner read and execute the file.
    /// </exception>
    /// <exception cref="InvalidDataException"><paramref name="content"/> does not match the pin; nothing was written.</exception>
    /// <exception cref="IOException">The file cannot be written.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled before publication.</exception>
    public static async ValueTask Replace(string path, ReadOnlyMemory<byte> content, string sha256, UnixFileMode mode, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var expected = Sha256Pin.Parse(sha256);
        const UnixFileMode Required = UnixFileMode.UserRead | UnixFileMode.UserExecute;
        if ((mode & Required) != Required)
        {
            throw new ArgumentException("The owner must be able to read and execute the installed file.", nameof(mode));
        }

        if (!SHA256.HashData(content.Span).AsSpan().SequenceEqual(expected))
        {
            throw new InvalidDataException("The executable does not match its pinned SHA-256.");
        }

        var destination = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        await AtomicFile.Replace(
            destination,
            async (stream, token) =>
            {
                await stream.WriteAsync(content, token).ConfigureAwait(false);
                if (!OperatingSystem.IsWindows() && stream is FileStream file)
                {
                    File.SetUnixFileMode(file.SafeFileHandle, mode);
                }
            },
            ct).ConfigureAwait(false);
    }
}
