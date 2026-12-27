using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a file that the operator names on the command line: bounded, and not through a symbolic link, because a link can lead to a file that the operator did not mean.</summary>
internal static class PolicyInputFile
{
    private const int Limit = 8 * 1024 * 1024;

    /// <summary>Reads the file, or standard input when the path is <c>-</c> and that is allowed.</summary>
    /// <param name="path">The path the operator supplied.</param>
    /// <param name="standardInput">Whether <c>-</c> reads standard input.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <param name="openStandardInput">Opens standard input, or <see langword="null"/> for the process's own.</param>
    /// <exception cref="IOException">The file cannot be read, is a symbolic link or holds more than 8 MiB.</exception>
    public static async Task<byte[]> Read(string path, bool standardInput, CancellationToken ct, Func<Stream>? openStandardInput = null)
    {
        try
        {
            if (standardInput && path == "-")
            {
                using var input = (openStandardInput ?? Console.OpenStandardInput)();
                return await BoundedReader.ReadToEnd(input, Limit, ct).ConfigureAwait(false) ?? throw new InputFileException("The file is larger than 8 MiB.");
            }

            var full = Path.GetFullPath(path);
            if (new FileInfo(full).LinkTarget is not null)
            {
                throw new InputFileException("The file is a symbolic link, which is not followed.");
            }

            return await BoundedReader.ReadFile(full, Limit, ct).ConfigureAwait(false) ?? throw new InputFileException("The file is larger than 8 MiB.");
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new InputFileException("The file cannot be read.", exception);
        }
    }
}
