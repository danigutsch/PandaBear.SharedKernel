using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the files that an endpoint declaration references, relative to the declaration's directory and without following symbolic links.</summary>
internal static class EndpointFiles
{
    private const int MaxBytes = 1_048_576;

    /// <summary>Reads a bounded file.</summary>
    /// <param name="directory">The directory of the declaration.</param>
    /// <param name="reference">The repository-relative path.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="IOException">The file cannot be read, or is larger than 1 MiB.</exception>
    public static async Task<byte[]> Read(string directory, string reference, CancellationToken ct)
    {
        byte[]? bytes;
        try
        {
            bytes = await BoundedReader.ReadFile(RepositoryPath.Parse(reference).ResolveUnder(directory), MaxBytes, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            // WHY: the message of a framework exception names the full path, which a transcript does not need.
            throw new InputFileException(ex is FileNotFoundException or DirectoryNotFoundException ? "The file does not exist." : "The file cannot be read.", ex);
        }

        return bytes ?? throw new InputFileException("The file is larger than 1 MiB.");
    }

    /// <summary>Reads a bounded file as UTF-8 text.</summary>
    /// <exception cref="IOException">The file cannot be read, is larger than 1 MiB or is not UTF-8.</exception>
    public static async Task<string> ReadText(string directory, string reference, CancellationToken ct)
    {
        var bytes = await Read(directory, reference, ct).ConfigureAwait(false);
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException ex)
        {
            throw new InputFileException("The file is not UTF-8 text.", ex);
        }
    }
}
