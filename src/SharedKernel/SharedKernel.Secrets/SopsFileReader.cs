using System.Text;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>Reads the key holders of a SOPS file from disk, without a process and without decrypting.</summary>
public static class SopsFileReader
{
    private static readonly TimeSpan DefaultReadTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Reads the file (YAML or JSON by its extension, at most 16 MiB) and returns the key holders that its metadata names.
    /// A missing file is a not-found result; an unreadable, empty, oversized, or unsupported file is an error.
    /// </summary>
    /// <param name="absoluteFile">The absolute path of the encrypted file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="readTimeout">The longest the read may take; ten seconds by default. A FIFO or device that never ends is an error, not a hang.</param>
    /// <returns>The key holders or an error that never echoes file content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="absoluteFile"/> is <see langword="null"/>.</exception>
    public static async Task<Result<SopsFileRecipients>> ReadRecipients(string absoluteFile, CancellationToken cancellationToken, TimeSpan? readTimeout = null) =>
        await Read(absoluteFile, readTimeout, SopsMetadataReader.Read, cancellationToken).ConfigureAwait(false);

    /// <summary>Reads the direct age recipients of a SOPS JSON or YAML file of at most 16 MiB. Each recipient must have its own wrapping of the data key.</summary>
    /// <param name="absoluteFile">The absolute path of the encrypted file.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="readTimeout">The longest the read may take. The default is ten seconds.</param>
    /// <returns>The direct key holders and any content concerns, or a content-free error.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="absoluteFile"/> is null.</exception>
    public static async Task<Result<SopsFileRecipients>> ReadDirectAgeRecipients(string absoluteFile, CancellationToken cancellationToken, TimeSpan? readTimeout = null) =>
        await Read(absoluteFile, readTimeout, SopsMetadataReader.ReadDirectAge, cancellationToken).ConfigureAwait(false);

    private static async Task<Result<SopsFileRecipients>> Read(string absoluteFile, TimeSpan? readTimeout,
        Func<string, SopsFormat, Result<SopsFileRecipients>> readMetadata, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(absoluteFile);
        var invalid = ToolRuns.CheckFileArgument(absoluteFile);
        if (invalid is not null)
        {
            return Result.Invalid<SopsFileRecipients>(invalid, "file", invalid);
        }

        var extension = Path.GetExtension(absoluteFile);
        SopsFormat? format = extension.Equals(".yaml", StringComparison.OrdinalIgnoreCase) || extension.Equals(".yml", StringComparison.OrdinalIgnoreCase)
            ? SopsFormat.Yaml
            : extension.Equals(".json", StringComparison.OrdinalIgnoreCase) ? SopsFormat.Json : null;
        if (format is null)
        {
            return Result.Error<SopsFileRecipients>("Only YAML and JSON SOPS files have readable recipients.");
        }

        string text;
        try
        {
            var bytes = await Task.Run(async () => await BoundedReader.ReadFile(absoluteFile, SopsFileLimits.MaxBytes, cancellationToken).ConfigureAwait(false), cancellationToken).WaitAsync(readTimeout ?? DefaultReadTimeout, cancellationToken).ConfigureAwait(false);
            text = bytes is null ? string.Empty : Encoding.UTF8.GetString(bytes);
        }
        catch (TimeoutException)
        {
            return Result.Error<SopsFileRecipients>("The file did not finish reading (is it a FIFO or a device?).");
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Result.NotFound<SopsFileRecipients>("The file does not exist.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result.Error<SopsFileRecipients>("The file cannot be read.");
        }

        return text.Length == 0 ? Result.Error<SopsFileRecipients>("The file is empty or larger than 16 MiB.") : readMetadata(text, format.Value);
    }
}
