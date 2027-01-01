using System.Buffers;
using System.Globalization;
using System.Text;

namespace SharedKernel.IO;

/// <summary>
/// Reads a whole file, stream or HTTP content into memory only when it holds no more than a limit, for small inputs such as
/// configuration files, reports, and API responses.
/// </summary>
public static class BoundedReader
{
    /// <summary>A limit of 16 MiB for a file that a person or a tool writes as text, such as configuration, source code or a document.</summary>
    public const int TextFileLimit = 16 * 1024 * 1024;

    /// <summary>A limit of 256 MiB for a file that a tool generates, such as a report or a log.</summary>
    public const int ReportFileLimit = 256 * 1024 * 1024;

    private const int BufferSize = 81_920;

    /// <summary>Reads a file as <see cref="File.ReadAllBytes(string)"/> does, and fails when it has more than <paramref name="maxBytes"/> bytes.</summary>
    /// <param name="path">The file to read.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <returns>The content.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="IOException">The file does not exist, cannot be read, or has more than <paramref name="maxBytes"/> bytes.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    public static byte[] ReadAllBytes(string path, int maxBytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        using var stream = new FileStream(path, Options(FileOptions.SequentialScan));
        return ReadToEnd(stream, maxBytes) ?? throw TooLarge(path, maxBytes);
    }

    /// <summary>Reads a file as <see cref="File.ReadAllBytesAsync"/> does, and fails when it has more than <paramref name="maxBytes"/> bytes.</summary>
    /// <param name="path">The file to read.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The content.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="IOException">The file does not exist, cannot be read, or has more than <paramref name="maxBytes"/> bytes.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<byte[]> ReadAllBytes(string path, int maxBytes, CancellationToken ct) =>
        await ReadFile(path, maxBytes, ct).ConfigureAwait(false) ?? throw TooLarge(path, maxBytes);

    /// <summary>
    /// Reads a file as <see cref="File.ReadAllText(string)"/> does, and fails when it has more than <paramref name="maxBytes"/> bytes.
    /// A byte order mark selects the encoding, which is UTF-8 without one.
    /// </summary>
    /// <param name="path">The file to read.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <returns>The text, without a byte order mark.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="IOException">The file does not exist, cannot be read, or has more than <paramref name="maxBytes"/> bytes.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    public static string ReadAllText(string path, int maxBytes) => Decode(ReadAllBytes(path, maxBytes));

    /// <summary>
    /// Reads a file as <see cref="File.ReadAllTextAsync(string, CancellationToken)"/> does, and fails when it has more than
    /// <paramref name="maxBytes"/> bytes. A byte order mark selects the encoding, which is UTF-8 without one.
    /// </summary>
    /// <param name="path">The file to read.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The text, without a byte order mark.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="IOException">The file does not exist, cannot be read, or has more than <paramref name="maxBytes"/> bytes.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<string> ReadAllText(string path, int maxBytes, CancellationToken ct) =>
        Decode(await ReadAllBytes(path, maxBytes, ct).ConfigureAwait(false));

    /// <summary>
    /// Reads a text reader to its end, and fails when it has more than <paramref name="maxCharacters"/> characters. Text over
    /// the limit is read and discarded before the failure, so a process that writes the text does not block on a full pipe.
    /// </summary>
    /// <param name="reader">The reader, such as the standard output of a process. It stays open and is owned by the caller.</param>
    /// <param name="maxCharacters">The largest number of characters accepted.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCharacters"/> is negative.</exception>
    /// <exception cref="IOException">The text cannot be read, or has more than <paramref name="maxCharacters"/> characters.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<string> ReadAllText(TextReader reader, int maxCharacters, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCharacters);
        var text = new StringBuilder();
        var buffer = new char[BufferSize / sizeof(char)];
        var isTooLong = false;
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
        {
            isTooLong |= read > maxCharacters - text.Length;
            if (isTooLong)
            {
                text.Clear();
            }
            else
            {
                text.Append(buffer, 0, read);
            }
        }

        return isTooLong
            ? throw new IOException(string.Create(CultureInfo.InvariantCulture, $"The text has more than {maxCharacters} characters."))
            : text.ToString();
    }

    /// <summary>
    /// Reads the file at <paramref name="path"/>, or returns <see langword="null"/> when it has more than
    /// <paramref name="maxBytes"/> bytes, also when it grows past the limit while it is read. Other processes may write,
    /// rename, or delete the file during the read.
    /// </summary>
    /// <param name="path">The file to read.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when the file holds more than <paramref name="maxBytes"/> bytes.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is <see langword="null"/> or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory on the path does not exist.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<byte[]?> ReadFile(string path, int maxBytes, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        var stream = new FileStream(path, Options(FileOptions.Asynchronous | FileOptions.SequentialScan));
        await using (stream.ConfigureAwait(false))
        {
            return await ReadToEnd(stream, maxBytes, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads HTTP content, such as an API response body, or returns <see langword="null"/> when it has more than
    /// <paramref name="maxBytes"/> bytes: a declared <c>Content-Length</c> over the limit is refused without reading, and
    /// content that passes the limit while it is read is refused then, as <see cref="ReadToEnd(Stream, int, CancellationToken)"/> does.
    /// </summary>
    /// <param name="content">The content to read. It stays owned by the caller.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when it holds more than <paramref name="maxBytes"/> bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="HttpRequestException">The content cannot be read from the connection.</exception>
    /// <exception cref="IOException">The content cannot be read.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<byte[]?> ReadContent(HttpContent content, int maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        if (content.Headers.ContentLength > maxBytes)
        {
            return null;
        }

        var source = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            return await ReadToEnd(source, maxBytes, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads <paramref name="source"/> from its current position to its end, or returns <see langword="null"/> as soon
    /// as it has more than <paramref name="maxBytes"/> bytes. A seekable stream whose remaining length is already over the
    /// limit is refused without reading; any stream that grows while it is read is refused when the limit is passed.
    /// </summary>
    /// <param name="source">The stream to read. It stays open and is owned by the caller.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The bytes read, or <see langword="null"/> when the stream holds more than <paramref name="maxBytes"/> bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<byte[]?> ReadToEnd(Stream source, int maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        if (source.CanSeek && source.Length - source.Position > maxBytes)
        {
            return null;
        }

        var content = new MemoryStream();
        await using (content.ConfigureAwait(false))
        {
            var buffer = new byte[BufferSize];
            int read;
            while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                if (content.Length + read > maxBytes)
                {
                    return null;
                }

                await content.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            }

            return content.ToArray();
        }
    }

    /// <summary>Reads <paramref name="source"/> without waiting on a task, as <see cref="ReadToEnd(Stream, int, CancellationToken)"/> does.</summary>
    /// <param name="source">The stream to read. It stays open and is owned by the caller.</param>
    /// <param name="maxBytes">The largest number of bytes accepted.</param>
    /// <returns>The bytes read, or <see langword="null"/> when the stream holds more than <paramref name="maxBytes"/> bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    public static byte[]? ReadToEnd(Stream source, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        if (source.CanSeek && source.Length - source.Position > maxBytes)
        {
            return null;
        }

        using var content = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            int read;
            while ((read = source.Read(buffer)) > 0)
            {
                if (content.Length + read > maxBytes)
                {
                    return null;
                }

                content.Write(buffer.AsSpan(0, read));
            }

            return content.ToArray();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer, clearArray: true);
        }
    }

    private static FileStreamOptions Options(FileOptions options) => new()
    {
        Mode = FileMode.Open,
        Access = FileAccess.Read,
        Share = FileShare.ReadWrite | FileShare.Delete,
        Options = options,
    };

    private static string Decode(byte[] content)
    {
        using var reader = new StreamReader(new MemoryStream(content), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static IOException TooLarge(string path, int maxBytes) =>
        new(string.Create(CultureInfo.InvariantCulture, $"The file '{path}' has more than {maxBytes} bytes."));
}
