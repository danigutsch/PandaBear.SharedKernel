using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads a restored file as strict UTF-8 text within a limit.</summary>
internal static class RadicaleText
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Reads one file, or records why it cannot be read.</summary>
    /// <param name="path">The file.</param>
    /// <param name="rel">The name that a diagnostic gives it.</param>
    /// <param name="limit">The largest size in bytes.</param>
    /// <param name="failures">Receives the reason when the file is oversized, unreadable or not UTF-8.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The text, or <see langword="null"/> when a failure was recorded.</returns>
    internal static async Task<string?> Read(string path, string rel, int limit, List<string> failures, CancellationToken ct)
    {
        try
        {
            var bytes = await BoundedReader.ReadFile(path, limit, ct).ConfigureAwait(false);
            if (bytes is not null)
            {
                return Utf8.GetString(bytes);
            }

            failures.Add($"{rel}: larger than {limit / 1024} KiB, which no calendar object or property file is");
        }
        catch (DecoderFallbackException)
        {
            failures.Add($"{rel}: unreadable (not valid UTF-8)");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failures.Add($"{rel}: unreadable");
        }

        return null;
    }
}
