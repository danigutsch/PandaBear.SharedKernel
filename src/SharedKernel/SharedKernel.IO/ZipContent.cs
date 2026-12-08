using System.IO.Compression;

namespace SharedKernel.IO;

/// <summary>Reads a named file from a ZIP archive whose downloaded bytes have already been bounded.</summary>
public static class ZipContent
{
    /// <summary>Reads the sole regular file of a ZIP archive.</summary>
    /// <param name="archive">The ZIP archive, positioned at its start. It stays open.</param>
    /// <param name="member">The exact file name expected in the archive.</param>
    /// <param name="maxBytes">The largest accepted uncompressed file, in bytes.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The verified member's bytes. The caller verifies any required content digest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="archive"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="member"/> is null or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="InvalidDataException">The archive does not contain exactly the named regular file within the limit.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<byte[]> ReadSingleFile(Stream archive, string member, int maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrEmpty(member);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        ct.ThrowIfCancellationRequested();

        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        const FileAttributes NonFile = FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Device;
        const int UnixTypeMask = 0xF000;
        const int UnixRegularFile = 0x8000;
        if (zip.Entries is not [var file] || !string.Equals(file.FullName, member, StringComparison.Ordinal)
            || file.Name.Length == 0 || (file.ExternalAttributes & (int)NonFile) != 0
            || ((file.ExternalAttributes >> 16) & UnixTypeMask) is not (0 or UnixRegularFile))
        {
            throw new InvalidDataException($"Expected a single regular file named {member}.");
        }

        if (file.Length > maxBytes)
        {
            throw new InvalidDataException($"Archive entry {member} is larger than {maxBytes} bytes.");
        }

        var content = await file.OpenAsync(ct).ConfigureAwait(false);
        await using (content.ConfigureAwait(false))
        {
            var bytes = await BoundedReader.ReadToEnd(content, maxBytes, ct).ConfigureAwait(false);
            return bytes is not null && bytes.LongLength == file.Length
                ? bytes
                : throw new InvalidDataException($"Archive entry {member} does not match its declared length.");
        }
    }
}
