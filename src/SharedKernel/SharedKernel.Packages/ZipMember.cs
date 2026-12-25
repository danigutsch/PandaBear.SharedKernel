using System.IO.Compression;
using SharedKernel.IO;

namespace SharedKernel.Packages;

/// <summary>Reads one named entry of a ZIP archive that holds others too.</summary>
internal static class ZipMember
{
    /// <summary>Returns the content of the only entry named exactly <paramref name="member"/>.</summary>
    /// <exception cref="InvalidDataException">
    /// The archive is malformed, does not have exactly one such entry, or the entry is larger than <paramref name="maxBytes"/>.
    /// </exception>
    public static async Task<byte[]> Read(byte[] archive, string member, int maxBytes, CancellationToken cancellationToken)
    {
        using var content = new MemoryStream(archive, writable: false);
        using var zip = new ZipArchive(content, ZipArchiveMode.Read);
        if (zip.Entries.Where(entry => string.Equals(entry.FullName, member, StringComparison.Ordinal)).Take(2).ToArray() is not [var file])
        {
            throw new InvalidDataException($"The archive does not have exactly one entry {member}.");
        }

        if (file.Length > maxBytes)
        {
            throw TooLarge(member, maxBytes);
        }

        var stream = await file.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using (stream.ConfigureAwait(false))
        {
            return await BoundedReader.ReadToEnd(stream, maxBytes, cancellationToken).ConfigureAwait(false)
                ?? throw TooLarge(member, maxBytes);
        }
    }

    private static InvalidDataException TooLarge(string member, int maxBytes) => new($"Archive entry {member} is larger than {maxBytes} bytes.");
}
