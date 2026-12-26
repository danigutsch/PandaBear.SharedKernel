using System.Formats.Tar;
using System.Security.Cryptography;
using SharedKernel.InputNormalization;

namespace SharedKernel.CI;

/// <summary>Downloads the archive of a job image's inputs and unpacks exactly the listed files, each checked against its hash.</summary>
internal static class ImageInputsUnpacker
{
    private const int BufferSize = 81_920;

    /// <summary>Downloads the archive of <paramref name="request"/> to the new file <paramref name="archive"/> and requires its SHA-256.</summary>
    /// <exception cref="InvalidDataException">The archive is too large or has another SHA-256.</exception>
    public static async Task Download(ReleaseAssetClient assets, ImageInputsRequest request, string archive, CancellationToken ct)
    {
        var file = new FileStream(archive, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            await assets.Copy(request.Address, file, request.MaxBytes, "the archive limit of " + DataSize.Format(request.MaxBytes), ct).ConfigureAwait(false);
            await file.FlushAsync(ct).ConfigureAwait(false);
            file.Position = 0;
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)), request.Sha256, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The archive at {request.Address} does not match the given SHA-256.");
            }
        }
    }

    /// <summary>Writes the entries of <paramref name="archive"/> under <paramref name="files"/>, which must be exactly the files of <paramref name="listed"/> with their hashes.</summary>
    /// <exception cref="InvalidDataException">The archive is not a tar archive, or its files are not exactly the listed ones.</exception>
    public static async Task Unpack(string archive, SortedDictionary<string, string> listed, string files, CancellationToken ct)
    {
        var remaining = listed.Keys.ToHashSet(StringComparer.Ordinal);
        var stream = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true);
        await using (stream.ConfigureAwait(false))
        {
            var reader = new TarReader(stream, leaveOpen: true);
            await using (reader.ConfigureAwait(false))
            {
                while (await Next(reader, ct).ConfigureAwait(false) is { } entry)
                {
                    // WHY: Only an exact listed name passes, and the list holds no path that leaves the directory.
                    if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || !remaining.Remove(entry.Name))
                    {
                        throw new InvalidDataException(
                            $"The archive holds {ControlCharacters.Escape(entry.Name)}, which is not a regular file that {ImageInputList.FileName} lists once.");
                    }

                    await WriteVerified(entry, Path.Join(files, entry.Name), listed[entry.Name], ct).ConfigureAwait(false);
                }
            }
        }

        if (remaining.Order(StringComparer.Ordinal).FirstOrDefault() is { } missing)
        {
            throw new InvalidDataException($"The archive lacks {ControlCharacters.Escape(missing)}, which {ImageInputList.FileName} lists.");
        }
    }

    private static async ValueTask<TarEntry?> Next(TarReader reader, CancellationToken ct)
    {
        try
        {
            return await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FormatException or EndOfStreamException or NotSupportedException or InvalidDataException)
        {
            throw new InvalidDataException("The archive is not a valid tar archive.", exception);
        }
    }

    private static async Task WriteVerified(TarEntry entry, string path, string hash, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, useAsync: true);
        await using (file.ConfigureAwait(false))
        {
            if (entry.DataStream is { } data)
            {
                await data.CopyToAsync(file, ct).ConfigureAwait(false);
            }

            // WHY: The written file is hashed, so the bytes that were checked are the bytes that a build reads.
            await file.FlushAsync(ct).ConfigureAwait(false);
            file.Position = 0;
            if (!string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(file, ct).ConfigureAwait(false)), hash, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{ControlCharacters.Escape(entry.Name)} in the archive does not match its SHA-256 in {ImageInputList.FileName}.");
            }
        }
    }
}
