using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Builds PAX tar archives in memory for extraction tests.</summary>
internal static class TarFixture
{
    /// <summary>Returns an uncompressed tar stream positioned at its start.</summary>
    public static MemoryStream Create(params TarEntrySpec[] entries)
    {
        var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var entry in entries)
            {
                var tarEntry = new PaxTarEntry(entry.Type, entry.Name)
                {
                    Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | (entry.Executable ? UnixFileMode.UserExecute : UnixFileMode.None),
                };
                if (entry.LinkName is not null)
                {
                    tarEntry.LinkName = entry.LinkName;
                }

                if (entry.Content is not null)
                {
                    tarEntry.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(entry.Content));
                }

                writer.WriteEntry(tarEntry);
            }
        }

        archive.Position = 0;
        return archive;
    }

    /// <summary>Returns the gzip-compressed bytes of an archive, as a release would publish it.</summary>
    public static byte[] Gzip(params TarEntrySpec[] entries)
    {
        using var tar = Create(entries);
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            tar.CopyTo(gzip);
        }

        return compressed.ToArray();
    }

    /// <summary>Lists the files, directories and links below a directory as sorted forward-slash paths.</summary>
    public static string[] Paths(string root) =>
        [.. Directory.EnumerateFileSystemEntries(root, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None })
            .Select(path => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)];

    /// <summary>Extracts an archive of the given entries into a directory.</summary>
    public static async Task Extract(string directory, TarExtraction options, CancellationToken ct, params TarEntrySpec[] entries)
    {
        using var archive = Create(entries);
        await TarContent.Extract(archive, directory, options, ct);
    }

    /// <summary>Copies one member of an archive of the given entries and returns the bytes the destination received.</summary>
    public static async Task<byte[]> CopyFile(string member, long maxBytes, CancellationToken ct, params TarEntrySpec[] entries)
    {
        using var archive = Create(entries);
        using var destination = new MemoryStream();
        await TarContent.CopyFile(archive, member, destination, maxBytes, ct);
        return destination.ToArray();
    }

    /// <summary>Copies one member that the archive of the given entries must reject and returns how many bytes the destination received.</summary>
    public static async Task<long> WrittenBeforeRejection(string member, long maxBytes, CancellationToken ct, params TarEntrySpec[] entries)
    {
        using var archive = Create(entries);
        using var destination = new MemoryStream();
        try
        {
            await TarContent.CopyFile(archive, member, destination, maxBytes, ct);
        }
        catch (InvalidDataException)
        {
            return destination.Length;
        }

        throw new InvalidOperationException("The archive accepted the member.");
    }
}
