using System.Buffers.Binary;
using System.Numerics;

namespace SharedKernel.Inventory.Tool;

/// <summary>SHA-1 (RFC 3174), kept in managed code for one purpose: the name-based identifiers of RFC 9562 version 5 are defined over it. It protects nothing.</summary>
internal static class ManagedSha1
{
    /// <summary>Computes the 20-byte digest.</summary>
    /// <param name="message">The bytes to hash.</param>
    internal static byte[] Hash(ReadOnlySpan<byte> message)
    {
        var padded = new byte[(message.Length + 9 + 63) / 64 * 64];
        message.CopyTo(padded);
        padded[message.Length] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(padded.AsSpan(padded.Length - 8), (ulong)message.Length * 8);
        uint[] state = [0x67452301, 0xEFCDAB89, 0x98BADCFE, 0x10325476, 0xC3D2E1F0];
        var words = new uint[80];
        for (var block = 0; block < padded.Length; block += 64)
        {
            Round(padded.AsSpan(block, 64), words, state);
        }

        var digest = new byte[20];
        for (var index = 0; index < state.Length; index++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(digest.AsSpan(index * 4), state[index]);
        }

        return digest;
    }

    private static void Round(ReadOnlySpan<byte> block, uint[] words, uint[] state)
    {
        for (var index = 0; index < 16; index++)
        {
            words[index] = BinaryPrimitives.ReadUInt32BigEndian(block[(index * 4)..]);
        }

        for (var index = 16; index < 80; index++)
        {
            words[index] = BitOperations.RotateLeft(words[index - 3] ^ words[index - 8] ^ words[index - 14] ^ words[index - 16], 1);
        }

        var (a, b, c, d, e) = (state[0], state[1], state[2], state[3], state[4]);
        for (var index = 0; index < 80; index++)
        {
            var (function, constant) = index switch
            {
                < 20 => ((b & c) | (~b & d), 0x5A827999u),
                < 40 => (b ^ c ^ d, 0x6ED9EBA1u),
                < 60 => ((b & c) | (b & d) | (c & d), 0x8F1BBCDCu),
                _ => (b ^ c ^ d, 0xCA62C1D6u)
            };
            var next = BitOperations.RotateLeft(a, 5) + function + e + constant + words[index];
            (e, d, c, b, a) = (d, c, BitOperations.RotateLeft(b, 30), a, next);
        }

        state[0] += a;
        state[1] += b;
        state[2] += c;
        state[3] += d;
        state[4] += e;
    }
}
