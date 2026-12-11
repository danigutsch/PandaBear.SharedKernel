using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace SharedKernel.Cryptography;

/// <summary>BLAKE2b as specified by RFC 7693: sequential mode, optional key, digest lengths from 1 to 64 bytes.</summary>
internal sealed class Blake2b : IDisposable
{
    /// <summary>The largest digest length in bytes.</summary>
    internal const int MaximumDigestLength = 64;

    /// <summary>The largest key length in bytes.</summary>
    internal const int MaximumKeyLength = 64;

    private const int BlockLength = 128;

    private static readonly ulong[] InitialValues =
    [
        0x6a09e667f3bcc908UL, 0xbb67ae8584caa73bUL, 0x3c6ef372fe94f82bUL, 0xa54ff53a5f1d36f1UL,
        0x510e527fade682d1UL, 0x9b05688c2b3e6c1fUL, 0x1f83d9abfb41bd6bUL, 0x5be0cd19137e2179UL,
    ];

    // Row i of the message schedule; rounds 10 and 11 reuse rows 0 and 1.
    private static readonly byte[] Schedule =
    [
        0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
        14, 10, 4, 8, 9, 15, 13, 6, 1, 12, 0, 2, 11, 7, 5, 3,
        11, 8, 12, 0, 5, 2, 15, 13, 10, 14, 3, 6, 7, 1, 9, 4,
        7, 9, 3, 1, 13, 12, 11, 14, 2, 6, 5, 10, 4, 0, 15, 8,
        9, 0, 5, 7, 2, 4, 10, 15, 14, 1, 11, 12, 6, 8, 3, 13,
        2, 12, 6, 10, 0, 11, 8, 3, 4, 13, 7, 5, 15, 14, 1, 9,
        12, 5, 1, 15, 14, 13, 4, 10, 0, 7, 6, 3, 9, 2, 8, 11,
        13, 11, 7, 14, 12, 1, 3, 9, 5, 0, 15, 4, 8, 6, 2, 10,
        6, 15, 14, 9, 11, 3, 0, 8, 12, 2, 13, 7, 1, 4, 10, 5,
        10, 2, 8, 4, 7, 6, 1, 5, 15, 11, 9, 14, 3, 12, 13, 0,
    ];

    private readonly ulong[] state = new ulong[8];
    private readonly byte[] buffer = new byte[BlockLength];
    private readonly ulong[] message = new ulong[16];
    private readonly ulong[] work = new ulong[16];
    private readonly int digestLength;
    private int buffered;
    private ulong counter;
    private bool finished;

    /// <summary>Starts a hash.</summary>
    /// <param name="digestLength">The digest length in bytes, from 1 to 64.</param>
    /// <param name="key">The optional key, at most 64 bytes.</param>
    /// <exception cref="ArgumentOutOfRangeException">The digest or key length is outside the specified range.</exception>
    internal Blake2b(int digestLength, ReadOnlySpan<byte> key = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(digestLength, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(digestLength, MaximumDigestLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(key.Length, MaximumKeyLength);
        this.digestLength = digestLength;
        InitialValues.CopyTo(state, 0);
        state[0] ^= 0x01010000UL ^ ((ulong)key.Length << 8) ^ (uint)digestLength;
        if (key.Length > 0)
        {
            key.CopyTo(buffer);
            buffered = BlockLength;
        }
    }

    /// <summary>Hashes one message.</summary>
    /// <param name="data">The message.</param>
    /// <param name="digestLength">The digest length in bytes, from 1 to 64.</param>
    /// <param name="key">The optional key.</param>
    /// <exception cref="ArgumentOutOfRangeException">The digest or key length is outside the specified range.</exception>
    internal static byte[] Hash(ReadOnlySpan<byte> data, int digestLength, ReadOnlySpan<byte> key = default)
    {
        using var hash = new Blake2b(digestLength, key);
        hash.Update(data);
        return hash.Finish();
    }

    /// <summary>Adds message bytes.</summary>
    /// <param name="data">The bytes.</param>
    /// <exception cref="InvalidOperationException">The digest was already finished.</exception>
    internal void Update(ReadOnlySpan<byte> data)
    {
        if (finished)
        {
            throw new InvalidOperationException("The hash is finished.");
        }

        while (data.Length > 0)
        {
            // The last block must be compressed with the final flag, so a full buffer waits for more input.
            if (buffered == BlockLength)
            {
                Compress(buffer, BlockLength, last: false);
                buffered = 0;
            }

            var take = Math.Min(BlockLength - buffered, data.Length);
            data[..take].CopyTo(buffer.AsSpan(buffered));
            buffered += take;
            data = data[take..];
        }
    }

    /// <summary>Completes the hash and returns the digest.</summary>
    /// <exception cref="InvalidOperationException">The digest was already finished.</exception>
    internal byte[] Finish()
    {
        if (finished)
        {
            throw new InvalidOperationException("The hash is finished.");
        }

        finished = true;
        buffer.AsSpan(buffered).Clear();
        Compress(buffer, buffered, last: true);
        var digest = new byte[digestLength];
        Span<byte> word = stackalloc byte[8];
        for (var offset = 0; offset < digest.Length; offset += 8)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(word, state[offset / 8]);
            word[..Math.Min(8, digest.Length - offset)].CopyTo(digest.AsSpan(offset));
        }

        return digest;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(AsBytes(state));
        CryptographicOperations.ZeroMemory(buffer);
        CryptographicOperations.ZeroMemory(AsBytes(message));
        CryptographicOperations.ZeroMemory(AsBytes(work));
    }

    /// <summary>Gets a value indicating whether the chaining state, the buffer and the working vectors hold only zeros.</summary>
    internal bool IsWiped => state.All(static word => word == 0) && buffer.All(static b => b == 0) && message.All(static word => word == 0) && work.All(static word => word == 0);

    private static Span<byte> AsBytes(ulong[] words) => MemoryMarshal.AsBytes(words.AsSpan());

    private void Compress(byte[] block, int bytesInBlock, bool last)
    {
        counter += (ulong)bytesInBlock;
        for (var i = 0; i < 16; i++)
        {
            message[i] = BinaryPrimitives.ReadUInt64LittleEndian(block.AsSpan(i * 8));
        }

        var v = work;
        for (var i = 0; i < 8; i++)
        {
            v[i] = state[i];
            v[i + 8] = InitialValues[i];
        }

        v[12] ^= counter;
        if (last)
        {
            v[14] = ~v[14];
        }

        for (var round = 0; round < 12; round++)
        {
            var s = Schedule.AsSpan((round % 10) * 16, 16);
            Mix(v, 0, 4, 8, 12, message[s[0]], message[s[1]]);
            Mix(v, 1, 5, 9, 13, message[s[2]], message[s[3]]);
            Mix(v, 2, 6, 10, 14, message[s[4]], message[s[5]]);
            Mix(v, 3, 7, 11, 15, message[s[6]], message[s[7]]);
            Mix(v, 0, 5, 10, 15, message[s[8]], message[s[9]]);
            Mix(v, 1, 6, 11, 12, message[s[10]], message[s[11]]);
            Mix(v, 2, 7, 8, 13, message[s[12]], message[s[13]]);
            Mix(v, 3, 4, 9, 14, message[s[14]], message[s[15]]);
        }

        for (var i = 0; i < 8; i++)
        {
            state[i] ^= v[i] ^ v[i + 8];
        }
    }

    private static void Mix(ulong[] v, int a, int b, int c, int d, ulong x, ulong y)
    {
        v[a] = v[a] + v[b] + x;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 32);
        v[c] += v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 24);
        v[a] = v[a] + v[b] + y;
        v[d] = BitOperations.RotateRight(v[d] ^ v[a], 16);
        v[c] += v[d];
        v[b] = BitOperations.RotateRight(v[b] ^ v[c], 63);
    }
}
