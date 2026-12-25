using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Builds release assets in memory and the pins that a configuration declares for them.</summary>
internal static class ExternalSamples
{
    /// <summary>The first bytes of an xz file, enough for the format to be recognized.</summary>
    public static readonly byte[] Xz = [0xfd, 0x37, 0x7a, 0x58, 0x5a, 0x00, 0x01];

    /// <summary>The first bytes of a bzip2 file, enough for the format to be recognized.</summary>
    public static readonly byte[] Bzip2 = [0x42, 0x5a, 0x68, 0x39, 0x02];

    /// <summary>The entries of the sample tool, below one top-level directory as a release has them.</summary>
    public static readonly ArchiveItem[] Tool = [new("tool-1.0/bin/run", "run", Executable: true), new("tool-1.0/readme.txt", "read me")];

    /// <summary>Returns the lowercase SHA-256 of <paramref name="content"/>.</summary>
    public static string Sha256(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Returns an uncompressed tar archive.</summary>
    public static byte[] Tar(params ArchiveItem[] items)
    {
        using var archive = new MemoryStream();
        using (var writer = new TarWriter(archive, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var item in items)
            {
                var entry = new PaxTarEntry(item.Link is null ? TarEntryType.RegularFile : TarEntryType.SymbolicLink, item.Name)
                {
                    ModificationTime = DateTimeOffset.UnixEpoch,
                    Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | (item.Executable ? UnixFileMode.UserExecute : UnixFileMode.None),
                };
                if (item.Link is null)
                {
                    entry.DataStream = new MemoryStream(Encoding.UTF8.GetBytes(item.Content));
                }
                else
                {
                    entry.LinkName = item.Link;
                }

                writer.WriteEntry(entry);
            }
        }

        return archive.ToArray();
    }

    /// <summary>Returns a gzip-compressed tar archive.</summary>
    public static byte[] TarGzip(params ArchiveItem[] items)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Tar(items));
        }

        return compressed.ToArray();
    }

    /// <summary>Returns a ZIP archive.</summary>
    public static byte[] Zip(params ArchiveItem[] items)
    {
        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var item in items)
            {
                using var entry = zip.CreateEntry(item.Name).Open();
                entry.Write(Encoding.UTF8.GetBytes(item.Content));
            }
        }

        return archive.ToArray();
    }

    /// <summary>Returns a ZIP archive with one entry whose content cannot be decompressed; the declared length is that of the item.</summary>
    public static byte[] DamagedZip(ArchiveItem item)
    {
        const int LocalHeaderLength = 30;
        const byte ReservedBlockType = 0x07;
        var archive = Zip(item);
        archive[LocalHeaderLength + Encoding.UTF8.GetByteCount(item.Name)] = ReservedBlockType;
        return archive;
    }

    /// <summary>Writes the entries below <paramref name="root"/> as an installation has them.</summary>
    public static void Write(string root, params ArchiveItem[] items)
    {
        foreach (var item in items)
        {
            var path = Path.Combine(root, item.Name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (item.Link is not null)
            {
                File.CreateSymbolicLink(path, item.Link);
                continue;
            }

            File.WriteAllText(path, item.Content);
            if (item.Executable && !OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
    }

    /// <summary>Returns the digest of the tree that holds exactly the entries.</summary>
    public static async Task<string> TreeSha256(params ArchiveItem[] items)
    {
        using var tree = new TemporaryDirectory();
        Write(tree.Path, items);
        return await FileTree.Digest(tree.Path, TestContext.Current.CancellationToken);
    }
}
