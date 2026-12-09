using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace SharedKernel.IO;

/// <summary>Compares a bounded gzip-compressed tar with an independent manifest, without extracting its files.</summary>
public static class TarBundle
{
    /// <summary>Reads all regular members through the gzip trailer, accepting only plain paths and directories.</summary>
    /// <param name="archive">The gzip stream positioned at its start. The stream stays open.</param>
    /// <param name="files">Canonical relative paths mapped to an expected SHA-256 hex digest or null for a name-only check.</param>
    /// <param name="maxBytes">Maximum compressed bytes, decompressed tar bytes including framing, and cumulative logical regular-file bytes.</param>
    /// <param name="maxEntries">Maximum number of manifest paths and physical tar headers, including extended headers.</param>
    /// <param name="ct">Cancels the verification.</param>
    /// <returns>Ordinally ordered per-name comparisons, or null if a repeated regular member makes the result ambiguous.</returns>
    /// <exception cref="ArgumentNullException">A required argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A bound is negative.</exception>
    /// <exception cref="InvalidDataException">An input is malformed, unsafe, or exceeds a bound.</exception>
    /// <exception cref="IOException">The archive could not be read.</exception>
    /// <exception cref="OperationCanceledException">The operation was canceled.</exception>
    public static async Task<IReadOnlyDictionary<string, TarMemberVerdict>?> Compare(Stream archive, IReadOnlyDictionary<string, string?> files, long maxBytes, int maxEntries, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegative(maxEntries);
        ct.ThrowIfCancellationRequested();
        var expected = ReadManifest(files, maxEntries);
        var verdicts = new SortedDictionary<string, TarMemberVerdict>(StringComparer.Ordinal);
        foreach (var name in expected.Keys)
        {
            verdicts.Add(name, TarMemberVerdict.Missing);
        }

        using var source = new GzipCompletionStream(archive, maxBytes);
        using var gzip = new GZipStream(source, CompressionMode.Decompress, leaveOpen: true);
        using var framed = new TarFramingStream(gzip, maxBytes, maxEntries);
        using var reader = new TarReader(framed, leaveOpen: true);
        try
        {
            bool unique = await CompareEntries(reader, expected, verdicts, maxBytes, ct).ConfigureAwait(false);
            await framed.Finish(source.Probe, ct).ConfigureAwait(false);
            return unique ? verdicts : null;
        }
        catch (Exception exception) when (exception is FormatException or EndOfStreamException or NotSupportedException or OverflowException or ArgumentException)
        {
            throw new InvalidDataException("The archive cannot be verified.", exception);
        }
    }

    private static Dictionary<string, string?> ReadManifest(IReadOnlyDictionary<string, string?> files, int maxEntries)
    {
        if (files.Count > maxEntries)
        {
            throw new InvalidDataException("The manifest exceeds its entry limit.");
        }

        var expected = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (name, digest) in files)
        {
            if (name.Length > 4096 || !name.Split('/').All(TarPath.IsPlainName) || (digest is not null && (digest.Length != 64 || !digest.All(char.IsAsciiHexDigit))))
            {
                throw new InvalidDataException("Invalid manifest member or digest.");
            }

            expected.Add(name, digest);
        }

        return expected;
    }

    private static async Task<bool> CompareEntries(TarReader reader, Dictionary<string, string?> expected, SortedDictionary<string, TarMemberVerdict> verdicts, long maxBytes, CancellationToken ct)
    {
        var members = new Dictionary<string, bool>(StringComparer.Ordinal);
        var duplicate = false;
        long remainingBytes = maxBytes;
        while (await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false) is { } entry)
        {
            if (entry.EntryType == TarEntryType.GlobalExtendedAttributes)
            {
                continue;
            }

            bool directory = entry.EntryType == TarEntryType.Directory;
            if (entry.Name.Length > 4096 || (!directory && !TarContent.IsRegularFile(entry)) || entry.Length > remainingBytes || (directory && entry.Length != 0))
            {
                throw new InvalidDataException("Unsupported archive member.");
            }

            var name = string.Join('/', TarPath.Parts(entry.Name, directory));
            if (!members.TryAdd(name, directory))
            {
                if (directory || members[name])
                {
                    throw new InvalidDataException("Conflicting archive directory.");
                }

                duplicate = true;
            }

            if (!directory)
            {
                // Sparse formats can describe more logical content than the physical tar payload.
                remainingBytes -= entry.Length;
                verdicts[name] = await CompareFile(entry, expected, name, ct).ConfigureAwait(false);
            }
        }

        CheckParents(members);
        return !duplicate;
    }

    private static void CheckParents(Dictionary<string, bool> members)
    {
        // A trailing slash puts a path immediately before all of its descendants, even when a sibling's name
        // sorts between "record" and "record/child". Looking at neighbors avoids allocating every possible prefix.
        string? filePrefix = null;
        foreach (var (prefix, directory) in members.Select(member => (Prefix: member.Key + "/", Directory: member.Value)).OrderBy(member => member.Prefix, StringComparer.Ordinal))
        {
            if (filePrefix is not null && prefix.StartsWith(filePrefix, StringComparison.Ordinal))
            {
                throw new InvalidDataException("An archive member is below a regular file.");
            }

            filePrefix = directory ? null : prefix;
        }
    }

    private static async Task<TarMemberVerdict> CompareFile(TarEntry entry, Dictionary<string, string?> expected, string name, CancellationToken ct)
    {
        var known = expected.TryGetValue(name, out var digest);
        var content = entry.DataStream ?? Stream.Null;
        if (digest is null)
        {
            await content.CopyToAsync(Stream.Null, ct).ConfigureAwait(false);
            return known ? TarMemberVerdict.Match : TarMemberVerdict.Unexpected;
        }

        var observed = await SHA256.HashDataAsync(content, ct).ConfigureAwait(false);
        return string.Equals(Convert.ToHexString(observed), digest, StringComparison.OrdinalIgnoreCase) ? TarMemberVerdict.Match : TarMemberVerdict.Changed;
    }
}
