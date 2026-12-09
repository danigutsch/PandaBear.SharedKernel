using System.IO.Compression;

namespace SharedKernel.Inventory.Tool;

/// <summary>An opened Jellyfin backup archive whose members are checked against their recorded CRC and read only up to a bound.</summary>
internal sealed class JellyfinArchive : IDisposable
{
    private const long MaximumArchiveBytes = 16L << 30;
    private const long MaximumUncompressedBytes = 64L << 30;
    private const int MaximumEntries = 1_000_000;
    private const int MaximumMemberBytes = 16 << 20;

    private readonly FileStream stream;
    private readonly ZipArchive zip;

    private JellyfinArchive(FileStream stream, ZipArchive zip)
    {
        this.stream = stream;
        this.zip = zip;
    }

    /// <summary>Opens an archive, or returns the reason that it is not one.</summary>
    /// <param name="path">The archive file.</param>
    /// <param name="failure">The reason, or <see langword="null"/> when the archive opened.</param>
    internal static JellyfinArchive? Open(string path, out string? failure)
    {
        FileStream? stream = null;
        ZipArchive? zip = null;
        try
        {
            stream = new FileStream(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.Asynchronous });
            if (stream.Length > MaximumArchiveBytes)
            {
                failure = "is larger than 16 GiB, which no Jellyfin backup is";
                return null;
            }

            zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count == 0)
            {
                failure = "holds no member";
                return null;
            }

            var archive = new JellyfinArchive(stream, zip);
            stream = null;
            zip = null;
            failure = null;
            return archive;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            failure = "is not a readable zip archive (" + ex.GetType().Name + ")";
            return null;
        }
        finally
        {
            zip?.Dispose();
            stream?.Dispose();
        }
    }

    /// <summary>
    /// Reads every member through to its end and compares its CRC-32 and length with the ones that the archive records. This is what notices an archive that a host which slept or lost
    /// power truncated mid-write, which a size check reports as healthy.
    /// </summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The reason that a member is damaged, or <see langword="null"/> when every member is whole.</returns>
    internal async Task<string?> Damage(CancellationToken ct)
    {
        if (zip.Entries.Count > MaximumEntries || zip.Entries.Sum(static entry => entry.Length) > MaximumUncompressedBytes)
        {
            return "holds more entries or more data than any Jellyfin backup does";
        }

        var buffer = new byte[81_920];
        foreach (var entry in zip.Entries)
        {
            if (!await Whole(entry, buffer, ct).ConfigureAwait(false))
            {
                return $"member {Display(entry.FullName)} fails its CRC";
            }
        }

        return null;
    }

    /// <summary>Finds a member by its path, treating <c>\</c> as <c>/</c> and ignoring case, because the writer joins with the platform separator.</summary>
    /// <param name="name">The path with forward slashes.</param>
    internal ZipArchiveEntry? Find(string name)
        => zip.Entries.FirstOrDefault(entry => string.Equals(entry.FullName.Replace('\\', '/'), name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads a member into memory when it is no larger than the bound.</summary>
    /// <param name="entry">The member.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task<byte[]?> Read(ZipArchiveEntry entry, CancellationToken ct)
    {
        if (entry.Length > MaximumMemberBytes)
        {
            return null;
        }

        var content = await entry.OpenAsync(ct).ConfigureAwait(false);
        await using (content.ConfigureAwait(false))
        {
            var bytes = new byte[entry.Length];
            await content.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
            return bytes;
        }
    }

    /// <summary>Closes the archive.</summary>
    public void Dispose()
    {
        zip.Dispose();
        stream.Dispose();
    }

    /// <summary>Replaces control characters in a member name that came from the archive.</summary>
    /// <param name="name">The name.</param>
    internal static string Display(string name) => "'" + PlacementText.Clean(name) + "'";

    private static async Task<bool> Whole(ZipArchiveEntry entry, byte[] buffer, CancellationToken ct)
    {
        try
        {
            var content = await entry.OpenAsync(ct).ConfigureAwait(false);
            await using (content.ConfigureAwait(false))
            {
                uint crc = 0;
                long total = 0;
                int read;
                while (total <= entry.Length && (read = await content.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    crc = ZipCrc.Update(crc, buffer.AsSpan(0, read));
                    total += read;
                }

                return total == entry.Length && crc == entry.Crc32;
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException)
        {
            return false;
        }
    }
}
