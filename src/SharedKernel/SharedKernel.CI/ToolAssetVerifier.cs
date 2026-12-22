using System.Formats.Tar;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace SharedKernel.CI;

/// <summary>Checks every file of a tool assets archive against the hashes of its manifest.</summary>
internal static class ToolAssetVerifier
{
    private const int BufferSize = 81_920;

    /// <summary>Throws unless the archive holds exactly the files of <paramref name="files"/>, each with its recorded hash.</summary>
    /// <param name="archive">Path of the archive.</param>
    /// <param name="files">The manifest's file hashes by name.</param>
    /// <param name="source">Names the manifest in an error message.</param>
    /// <param name="ct">Cancels reading.</param>
    /// <exception cref="InvalidDataException">A file is unlisted, missing or has another hash.</exception>
    public static async Task VerifyFiles(string archive, JsonObject files, string source, CancellationToken ct)
    {
        var stream = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            var reader = new TarReader(stream);
            await using (reader.ConfigureAwait(false))
            {
                HashSet<string> seen = new(StringComparer.Ordinal);
                while (await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false) is { DataStream: { } data } entry)
                {
                    var expected = files[entry.Name]?.GetValue<string>()
                        ?? throw new InvalidDataException($"{entry.Name} in the archive is not listed by {source}.");
                    var actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(data, ct).ConfigureAwait(false));
                    if (!string.Equals(actual, expected, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException($"{entry.Name} in the archive does not match its SHA-256 hash in {ToolAssets.ManifestFileName}.");
                    }

                    seen.Add(entry.Name);
                }

                if (files.Select(static file => file.Key).FirstOrDefault(name => !seen.Contains(name)) is { } missing)
                {
                    throw new InvalidDataException($"{missing} is listed by {source} but missing from the archive.");
                }
            }
        }
    }
}
