using System.Formats.Tar;
using System.IO.Compression;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Produces independently damaged framing and forwards streams to the public content verifier.</summary>
internal static class TarBundleFixture
{
    /// <summary>Compresses exactly the supplied raw tar bytes.</summary>
    internal static byte[] Gzip(byte[] bytes)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(bytes);
        }

        return buffer.ToArray();
    }

    /// <summary>Runs a complete comparison on a borrowed non-seekable source.</summary>
    internal static async Task<IReadOnlyDictionary<string, TarMemberVerdict>?> Compare(byte[] bytes, Dictionary<string, string?>? files = null, long maxBytes = 1_048_576, int maxEntries = 100)
    {
        using var input = new NonSeekableStream(bytes);
        return await TarBundle.Compare(input, files ?? [], maxBytes, maxEntries, TestContext.Current.CancellationToken);
    }

    /// <summary>Creates GNU sparse 1.0 maps with a single stored byte at offset 65535 in each regular file.</summary>
    internal static byte[] SparsePair(string major = "1", string minor = "0")
    {
        using var buffer = new MemoryStream();
        using (var writer = new TarWriter(buffer, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var name in new[] { "left", "right" })
            {
                var attributes = new Dictionary<string, string>
                {
                    ["GNU.sparse.major"] = major,
                    ["GNU.sparse.minor"] = minor,
                    ["GNU.sparse.name"] = name,
                    ["GNU.sparse.realsize"] = "65536",
                };
                var bytes = new byte[513];
                "2\n65535\n1\n65536\n0\n"u8.CopyTo(bytes);
                bytes[^1] = 42;
                using var data = new MemoryStream(bytes);
                writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "stored-" + name, attributes) { DataStream = data });
            }
        }

        return Gzip(buffer.ToArray());
    }

    /// <summary>Writes a tar with global POSIX metadata preceding a physical regular member.</summary>
    internal static byte[] GlobalEntry(string field, string value)
    {
        using var buffer = new MemoryStream();
        using (var writer = new TarWriter(buffer, TarEntryFormat.Pax, leaveOpen: true))
        {
            writer.WriteEntry(new PaxGlobalExtendedAttributesTarEntry(new Dictionary<string, string> { [field] = value }));
            writer.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, "stored"));
        }

        return Gzip(buffer.ToArray());
    }

    /// <summary>Produces a physically malformed tar or gzip member from a valid PAX fixture.</summary>
    internal static byte[] Damaged(string fault)
    {
        using var source = TarFixture.Create(new TarEntrySpec("record", "text"));
        var tar = source.ToArray();
        var gzip = Gzip(tar);
        if (fault == "nonzero file padding")
        {
            tar[^1025] = 0x7f;
            return Gzip(tar);
        }

        if (fault == "gzip crc")
        {
            gzip[^8] ^= 0x80;
            return gzip;
        }

        if (fault is "tar checksum" or "invalid size")
        {
            if (fault == "tar checksum")
            {
                tar[1] ^= 1;
            }
            else
            {
                tar[124] = (byte)'9';
            }

            return Gzip(tar);
        }

        return fault switch
        {
            "gzip footer" => gzip[..^1],
            "trailing garbage" => [.. gzip, 3, 5, 7],
            "trailing footer" => [.. gzip, .. gzip[^8..]],
            "partial header" => Gzip(tar[..333]),
            "partial data" => Gzip(tar[..550]),
            "no terminator" => Gzip(tar[..^1024]),
            "one end block" => Gzip(tar[..^512]),
            "nonzero tail" => Gzip([.. tar, 42]),
            "partial padding" => Gzip([.. tar, 0]),
            _ => throw new ArgumentOutOfRangeException(nameof(fault)),
        };
    }
}
