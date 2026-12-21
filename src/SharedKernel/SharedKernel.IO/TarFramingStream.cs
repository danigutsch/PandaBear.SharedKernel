using System.IO.Compression;

namespace SharedKernel.IO;

/// <summary>Checks and bounds physical tar records before TarReader interprets names or allocates metadata.</summary>
internal sealed class TarFramingStream(GZipStream gzip, long limit, int maxEntries) : ForwardReadStream
{
    private const int Block = 512;
    private readonly byte[] _header = new byte[Block];
    private int _headerOffset = Block;
    private long _data;
    private int _padding;
    private long _expanded;
    private int _entries;
    private bool _end;

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (buffer.IsEmpty)
        {
            return 0;
        }

        if (_headerOffset == Block && _data != 0)
        {
            var length = (int)Math.Min(buffer.Length, _data);
            await gzip.ReadExactlyAsync(buffer[..length], cancellationToken).ConfigureAwait(false);
            _data -= length;
            var padding = (int)Math.Clamp(_padding - _data, 0, length);
            if (buffer.Span.Slice(length - padding, padding).ContainsAnyExcept((byte)0))
            {
                throw new InvalidDataException("Invalid tar member padding.");
            }

            return length;
        }

        if (_headerOffset == Block)
        {
            if (_end)
            {
                return 0;
            }

            await gzip.ReadExactlyAsync(_header, cancellationToken).ConfigureAwait(false);
            _headerOffset = 0;
            _end = !_header.AsSpan().ContainsAnyExcept((byte)0);
            if (!_end)
            {
                var length = TarHeaderLength();
                if (length > limit - _expanded || ++_entries > maxEntries)
                {
                    throw new InvalidDataException("The archive exceeds its declared bounds.");
                }

                _data = checked((length + Block - 1) / Block * Block);
                _padding = (int)(_data - length);
            }

            Account(checked(Block + _data));
        }

        int bytes = Math.Min(buffer.Length, Block - _headerOffset);
        _header.AsMemory(_headerOffset, bytes).CopyTo(buffer);
        _headerOffset += bytes;
        return bytes;
    }

    /// <summary>Requires the second end record, zero block padding and the separately generated gzip member.</summary>
    /// <exception cref="InvalidDataException">The tar ending, gzip trailer or size is invalid.</exception>
    public async Task Finish(byte[] probe, CancellationToken ct)
    {
        if (!_end)
        {
            throw new InvalidDataException("Missing tar end record.");
        }

        var buffer = new byte[8192];
        var matched = 0;
        long padding = 0;
        int read;
        while ((read = await gzip.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            int start = 0;
            if (matched == 0)
            {
                start = buffer.AsSpan(0, read).IndexOfAnyExcept((byte)0);
                start = start < 0 ? read : start;
                padding += start;
                Account(start);
            }

            int size = read - start;
            if (size > probe.Length - matched || !buffer.AsSpan(start, size).SequenceEqual(probe.AsSpan(matched, size)))
            {
                throw new InvalidDataException("Invalid data after the tar end.");
            }

            matched += size;
        }

        // WHY: GZipStream can return EOF for a truncated input. Receiving the fresh next member also proves that the
        // original gzip footer was consumed and accepted. All bytes between the tar terminator and it must be zero.
        if (padding < Block || padding % Block != 0 || matched != probe.Length)
        {
            throw new InvalidDataException("Incomplete archive or gzip trailer.");
        }
    }

    private long TarHeaderLength()
    {
        int sum = 32 * 8;
        for (var index = 0; index < Block; index++)
        {
            if (index is < 148 or >= 156)
            {
                sum += _header[index];
            }
        }

        var size = Octal(_header.AsSpan(124, 12));
        if (Octal(_header.AsSpan(148, 8)) != sum || (size > 65536 && _header[156] is (byte)'x' or (byte)'g' or (byte)'L' or (byte)'K'))
        {
            throw new InvalidDataException("Invalid tar checksum or oversized tar metadata.");
        }

        return size;
    }

    private static long Octal(ReadOnlySpan<byte> field)
    {
        field = field.Trim((byte)' ').TrimEnd((byte)0);
        long number = 0;
        foreach (var digit in field)
        {
            if (digit is < (byte)'0' or > (byte)'7')
            {
                throw new InvalidDataException("Invalid tar numeric field.");
            }

            number = (number * 8) + digit - '0';
        }

        return number;
    }

    private void Account(long bytes)
    {
        if (bytes > limit - _expanded)
        {
            throw new InvalidDataException("The expanded archive exceeds its bound.");
        }

        _expanded += bytes;
    }
}
