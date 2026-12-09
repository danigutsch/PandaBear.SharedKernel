using System.IO.Compression;

namespace SharedKernel.IO.Tests;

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
