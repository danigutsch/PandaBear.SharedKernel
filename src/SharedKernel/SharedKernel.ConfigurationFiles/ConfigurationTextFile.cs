using System.Globalization;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.ConfigurationFiles;

/// <summary>
/// Reads a small configuration or declaration file, such as a YAML site declaration, as strict UTF-8 text: at most a
/// limit of bytes, without a leading byte order mark, and refusing invalid UTF-8.
/// </summary>
public static class ConfigurationTextFile
{
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads the text of the file at <paramref name="path"/>.</summary>
    /// <param name="path">The file to read.</param>
    /// <param name="description">Names the file at the start of each error, such as <c>The declaration</c>.</param>
    /// <param name="maxBytes">The largest number of bytes accepted, a whole number of kibibytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The text, without a leading UTF-8 byte order mark.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="path"/> or <paramref name="description"/> is <see langword="null"/>, empty, or white-space.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is not a positive multiple of 1024.</exception>
    /// <exception cref="FormatException">
    /// The file is larger than <paramref name="maxBytes"/>, with the message <c>{description} is larger than {n} KiB.</c>,
    /// or is not valid UTF-8, with the message <c>{description} is not valid UTF-8.</c>
    /// </exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="DirectoryNotFoundException">A directory on the path does not exist.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The path names a directory, or access is denied.</exception>
    public static async Task<string> Read(string path, string description, int maxBytes, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(description);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (maxBytes % 1024 != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxBytes), maxBytes, "The limit must be a whole number of kibibytes.");
        }

        var bytes = await BoundedReader.ReadFile(path, maxBytes, cancellationToken).ConfigureAwait(false)
            ?? throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"{description} is larger than {maxBytes / 1024} KiB."));
        var offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        try
        {
            return StrictUtf8.GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException($"{description} is not valid UTF-8.", exception);
        }
    }
}
