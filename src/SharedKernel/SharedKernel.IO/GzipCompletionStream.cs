using System.IO.Compression;
using System.Security.Cryptography;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.IO;

/// <summary>Appends a private, independently compressed member to prove the input ended on a gzip member boundary.</summary>
internal sealed class GzipCompletionStream : ForwardReadStream
{
    [System.Diagnostics.CodeAnalysis.SuppressMessage(RuleCategories.Usage, RuleIds.CA2213, Justification = "The verification caller owns the archive stream.")]
    private readonly Stream _archive;
    private readonly long _limit;
    private readonly byte[] _suffix;
    private long _read;
    private int _offset;
    private bool _end;

    /// <summary>Builds a fresh completion probe that the original file cannot already contain.</summary>
    public GzipCompletionStream(Stream archive, long limit)
    {
        _archive = archive;
        _limit = limit;
        Probe = RandomNumberGenerator.GetBytes(32);
        Probe[0] = 0xff;
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.NoCompression, leaveOpen: true))
        {
            gzip.Write(Probe);
        }

        _suffix = buffer.ToArray();
    }

    /// <summary>Expected final decompressed bytes, following all zero tar padding.</summary>
    public byte[] Probe { get; }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (!_end && !buffer.IsEmpty)
        {
            var count = await _archive.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (count > _limit - _read)
            {
                throw new InvalidDataException("The compressed archive exceeds its bound.");
            }

            _read += count;
            if (count != 0)
            {
                return count;
            }

            _end = true;
        }

        var length = Math.Min(buffer.Length, _suffix.Length - _offset);
        _suffix.AsMemory(_offset, length).CopyTo(buffer);
        _offset += length;
        return length;
    }
}
