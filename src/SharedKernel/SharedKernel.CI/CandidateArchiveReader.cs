using System.Formats.Tar;

namespace SharedKernel.CI;

/// <summary>
/// Reads the packages of a candidate out of a downloaded <see cref="CandidateArchive.FileName"/> without trusting it. The
/// caller verifies the hash of every package it takes.
/// </summary>
internal static class CandidateArchiveReader
{
    private const int BufferSize = 81_920;

    /// <summary>
    /// Writes into <paramref name="directory"/> each regular file of the archive whose entry name is exactly one of
    /// <paramref name="wanted"/>, and returns the names it wrote. The first entry of a name counts. Every other entry is
    /// read past without being written: an unlisted name, a name with a directory, a link, a directory, or a device.
    /// </summary>
    /// <param name="archive">The tar file.</param>
    /// <param name="wanted">The package file names to take, which the pin has validated as plain file names.</param>
    /// <param name="directory">The existing directory that receives the packages; it holds none of them yet.</param>
    /// <param name="maxPackageBytes">The largest accepted package.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="InvalidDataException">The file is not a tar archive, or a wanted package is larger than <paramref name="maxPackageBytes"/>.</exception>
    public static async Task<HashSet<string>> Extract(
        string archive, IReadOnlyCollection<string> wanted, string directory, long maxPackageBytes, CancellationToken ct)
    {
        var remaining = wanted.ToHashSet(StringComparer.Ordinal);
        HashSet<string> extracted = new(StringComparer.Ordinal);
        var stream = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            var reader = new TarReader(stream, leaveOpen: true);
            await using (reader.ConfigureAwait(false))
            {
                while (remaining.Count > 0 && await Next(reader, ct).ConfigureAwait(false) is { } entry)
                {
                    // WHY: Only an exact wanted name passes, so the entry name is never used as a path with directories.
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !remaining.Remove(entry.Name))
                    {
                        continue;
                    }

                    if (entry.Length > maxPackageBytes)
                    {
                        throw new InvalidDataException(
                            $"{entry.Name} in {CandidateArchive.FileName} exceeds the per-package limit of {DataSize.Format(maxPackageBytes)}.");
                    }

                    await Write(entry, Path.Combine(directory, entry.Name), ct).ConfigureAwait(false);
                    extracted.Add(entry.Name);
                }
            }
        }

        return extracted;
    }

    private static async ValueTask<TarEntry?> Next(TarReader reader, CancellationToken ct)
    {
        try
        {
            return await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FormatException or EndOfStreamException or NotSupportedException or InvalidDataException)
        {
            throw new InvalidDataException($"The release's {CandidateArchive.FileName} is not a valid tar archive.", exception);
        }
    }

    private static async Task Write(TarEntry entry, string path, CancellationToken ct)
    {
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            if (entry.DataStream is { } data)
            {
                await data.CopyToAsync(file, ct).ConfigureAwait(false);
            }
        }
    }
}
