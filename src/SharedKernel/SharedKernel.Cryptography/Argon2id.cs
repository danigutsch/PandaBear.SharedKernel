using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace SharedKernel.Cryptography;

/// <summary>Argon2id version 0x13 as specified by RFC 9106, with one thread: the lanes are filled one after the other, which gives the same tag as any other schedule.</summary>
internal static class Argon2id
{
    private const int BlockWords = 128;
    private const int BlockBytes = BlockWords * 8;
    private const int SyncPoints = 4;
    private const uint Version = 0x13;
    private const uint TypeArgon2id = 2;

    /// <summary>Gets or sets, for the current thread only, a callback that receives every secret-bearing working buffer right after it was wiped, so that tests can prove that nothing is left behind.</summary>
    [ThreadStatic]
    internal static Action<Array>? WipeObserver;

    /// <summary>Derives a tag.</summary>
    /// <param name="password">The password.</param>
    /// <param name="salt">The salt, at least 8 bytes.</param>
    /// <param name="parameters">The cost and output settings.</param>
    /// <param name="secret">The optional secret value.</param>
    /// <param name="associatedData">The optional associated data.</param>
    /// <exception cref="ArgumentOutOfRangeException">A parameter is outside the RFC or the limits; nothing was allocated.</exception>
    internal static byte[] Derive(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, Argon2idParameters parameters, ReadOnlySpan<byte> secret = default, ReadOnlySpan<byte> associatedData = default)
    {
        Validate(password.Length, salt.Length, parameters, secret.Length, associatedData.Length);
        var (iterations, memoryKibibytes, lanes, tagLength, _) = parameters;
        var segmentLength = memoryKibibytes / (SyncPoints * lanes);
        var laneLength = segmentLength * SyncPoints;
        var blockCount = laneLength * lanes;
        var memory = new ulong[checked(blockCount * BlockWords)];
        var initial = new byte[72];
        try
        {
            InitialHash(initial, password, salt, parameters, secret, associatedData);
            FirstBlocks(memory, initial, lanes, laneLength);
            var fill = new Filler(memory, iterations, lanes, laneLength, segmentLength, blockCount);
            fill.Run();
            return Finalize(memory, lanes, laneLength, tagLength);
        }
        finally
        {
            Wipe(memory);
            Wipe(initial);
        }
    }

    /// <summary>Computes the variable-length hash H' of RFC 9106 section 3.3.</summary>
    /// <param name="input">The input.</param>
    /// <param name="length">The output length in bytes, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">The length is not positive or exceeds the tag limit.</exception>
    internal static byte[] VariableLengthHash(ReadOnlySpan<byte> input, int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, Argon2idLimits.MaximumTagLength);
        var output = new byte[length];
        VariableLengthHash(input, output);
        return output;
    }

    private static void Validate(int passwordLength, int saltLength, Argon2idParameters parameters, int secretLength, int dataLength)
    {
        var (iterations, memory, lanes, tagLength, limits) = parameters;
        ArgumentOutOfRangeException.ThrowIfLessThan(lanes, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(lanes, limits.MaximumLanes);
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(iterations, limits.MaximumIterations);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(memory, limits.MaximumMemoryKibibytes);
        ArgumentOutOfRangeException.ThrowIfLessThan((long)memory, 8L * lanes);
        ArgumentOutOfRangeException.ThrowIfLessThan(tagLength, 4);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tagLength, Argon2idLimits.MaximumTagLength);
        ArgumentOutOfRangeException.ThrowIfLessThan(saltLength, Argon2idLimits.MinimumSaltLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(saltLength, Argon2idLimits.MaximumInputLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(passwordLength, Argon2idLimits.MaximumInputLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(secretLength, Argon2idLimits.MaximumInputLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dataLength, Argon2idLimits.MaximumInputLength);
    }

    private static void InitialHash(byte[] destination, ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, Argon2idParameters parameters, ReadOnlySpan<byte> secret, ReadOnlySpan<byte> data)
    {
        var (iterations, memory, lanes, tagLength, _) = parameters;
        using var hash = new Blake2b(Blake2b.MaximumDigestLength);
        Span<byte> word = stackalloc byte[4];
        Add(hash, word, (uint)lanes);
        Add(hash, word, (uint)tagLength);
        Add(hash, word, (uint)memory);
        Add(hash, word, (uint)iterations);
        Add(hash, word, Version);
        Add(hash, word, TypeArgon2id);
        Add(hash, word, (uint)password.Length);
        hash.Update(password);
        Add(hash, word, (uint)salt.Length);
        hash.Update(salt);
        Add(hash, word, (uint)secret.Length);
        hash.Update(secret);
        Add(hash, word, (uint)data.Length);
        hash.Update(data);

        var digest = hash.Finish();
        try
        {
            digest.CopyTo(destination, 0);
        }
        finally
        {
            Wipe(digest);
        }
    }

    private static void Add(Blake2b hash, Span<byte> word, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(word, value);
        hash.Update(word);
    }

    private static void FirstBlocks(ulong[] memory, byte[] initial, int lanes, int laneLength)
    {
        var block = new byte[BlockBytes];
        try
        {
            for (var lane = 0; lane < lanes; lane++)
            {
                foreach (var column in (ReadOnlySpan<uint>)[0, 1])
                {
                    BinaryPrimitives.WriteUInt32LittleEndian(initial.AsSpan(64), column);
                    BinaryPrimitives.WriteUInt32LittleEndian(initial.AsSpan(68), (uint)lane);
                    VariableLengthHash(initial, block);
                    var offset = ((lane * laneLength) + (int)column) * BlockWords;
                    for (var i = 0; i < BlockWords; i++)
                    {
                        memory[offset + i] = BinaryPrimitives.ReadUInt64LittleEndian(block.AsSpan(i * 8));
                    }
                }
            }
        }
        finally
        {
            Wipe(block);
        }
    }

    private static byte[] Finalize(ulong[] memory, int lanes, int laneLength, int tagLength)
    {
        var last = new ulong[BlockWords];
        var bytes = new byte[BlockBytes];
        try
        {
            for (var lane = 0; lane < lanes; lane++)
            {
                var offset = ((lane * laneLength) + laneLength - 1) * BlockWords;
                for (var i = 0; i < BlockWords; i++)
                {
                    last[i] ^= memory[offset + i];
                }
            }

            for (var i = 0; i < BlockWords; i++)
            {
                BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(i * 8), last[i]);
            }

            return VariableLengthHash(bytes, tagLength);
        }
        finally
        {
            Wipe(last);
            Wipe(bytes);
        }
    }

    private static void VariableLengthHash(ReadOnlySpan<byte> input, Span<byte> output)
    {
        Span<byte> prefix = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(prefix, (uint)output.Length);
        if (output.Length <= Blake2b.MaximumDigestLength)
        {
            using var single = new Blake2b(output.Length);
            single.Update(prefix);
            single.Update(input);
            var digest = single.Finish();
            digest.CopyTo(output);
            Wipe(digest);
            return;
        }

        var pieces = ((output.Length + 31) / 32) - 2;
        byte[] chunk;
        using (var first = new Blake2b(Blake2b.MaximumDigestLength))
        {
            first.Update(prefix);
            first.Update(input);
            chunk = first.Finish();
        }

        var written = 0;
        for (var i = 0; i < pieces; i++)
        {
            chunk.AsSpan(0, 32).CopyTo(output[written..]);
            written += 32;
            var next = Blake2b.Hash(chunk, i == pieces - 1 ? output.Length - (32 * pieces) : Blake2b.MaximumDigestLength);
            Wipe(chunk);
            chunk = next;
        }

        chunk.CopyTo(output[written..]);
        Wipe(chunk);
    }

    private sealed class Filler(ulong[] memory, int passes, int lanes, int laneLength, int segmentLength, int blockCount)
    {
        // Row r holds the 16 consecutive words from 16 * r; column c holds the word pairs (2 * c, 2 * c + 1) of the eight rows.
        private readonly int[][] rows = BuildIndices(static (row, word) => (row * 16) + word);
        private readonly int[][] columns = BuildIndices(static (column, word) => (column * 2) + ((word / 2) * 16) + (word % 2));
        private readonly ulong[] addressBlock = new ulong[BlockWords];
        private readonly ulong[] inputBlock = new ulong[BlockWords];
        private readonly ulong[] scratch = new ulong[BlockWords];
        private readonly ulong[] mixed = new ulong[BlockWords];

        internal void Run()
        {
            try
            {
                for (var pass = 0; pass < passes; pass++)
                {
                    for (var slice = 0; slice < SyncPoints; slice++)
                    {
                        for (var lane = 0; lane < lanes; lane++)
                        {
                            FillSegment(pass, lane, slice);
                        }
                    }
                }
            }
            finally
            {
                Wipe(addressBlock);
                Wipe(scratch);
                Wipe(mixed);
            }
        }

        private void FillSegment(int pass, int lane, int slice)
        {
            var independent = pass == 0 && slice < 2;
            var start = pass == 0 && slice == 0 ? 2 : 0;
            if (independent)
            {
                Array.Clear(inputBlock);
                inputBlock[0] = (ulong)pass;
                inputBlock[1] = (ulong)lane;
                inputBlock[2] = (ulong)slice;
                inputBlock[3] = (ulong)blockCount;
                inputBlock[4] = (ulong)passes;
                inputBlock[5] = TypeArgon2id;
                if (start != 0)
                {
                    NextAddresses();
                }
            }

            for (var index = start; index < segmentLength; index++)
            {
                var current = (lane * laneLength) + (slice * segmentLength) + index;
                var previous = current % laneLength == 0 ? current + laneLength - 1 : current - 1;
                ulong random;
                if (independent)
                {
                    if (index % BlockWords == 0)
                    {
                        NextAddresses();
                    }

                    random = addressBlock[index % BlockWords];
                }
                else
                {
                    random = memory[previous * BlockWords];
                }

                var referenceLane = pass == 0 && slice == 0 ? lane : (int)((random / 0x1_0000_0000UL) % (ulong)lanes);
                var referenceIndex = ReferenceIndex(pass, slice, index, referenceLane == lane, (uint)random);
                var reference = (referenceLane * laneLength) + referenceIndex;
                Compress(previous, reference, current);
            }
        }

        private int ReferenceIndex(int pass, int slice, int index, bool sameLane, ulong low)
        {
            int area;
            if (pass == 0)
            {
                area = sameLane ? (slice * segmentLength) + index - 1 : (slice * segmentLength) + (index == 0 ? -1 : 0);
            }
            else
            {
                area = sameLane ? laneLength - segmentLength + index - 1 : laneLength - segmentLength + (index == 0 ? -1 : 0);
            }

            var relative = (ulong)area - 1 - (((ulong)area * ((low * low) / 0x1_0000_0000UL)) / 0x1_0000_0000UL);
            var startPosition = pass == 0 ? 0 : (slice + 1) * segmentLength;
            return (int)(((ulong)startPosition + relative) % (ulong)laneLength);
        }

        private void NextAddresses()
        {
            inputBlock[6]++;
            Permute(inputBlock, addressBlock);
            Permute(addressBlock, addressBlock);
        }

        // G(0, x): x XOR P(x), where P is the BLAKE2b-based permutation applied to rows and then to columns.
        private void Permute(ulong[] source, ulong[] destination)
        {
            source.AsSpan().CopyTo(mixed);
            PermuteRows(mixed);
            for (var i = 0; i < BlockWords; i++)
            {
                destination[i] = source[i] ^ mixed[i];
            }
        }

        private void Compress(int previous, int reference, int current)
        {
            var previousBlock = memory.AsSpan(previous * BlockWords, BlockWords);
            var referenceBlock = memory.AsSpan(reference * BlockWords, BlockWords);
            var target = memory.AsSpan(current * BlockWords, BlockWords);
            for (var i = 0; i < BlockWords; i++)
            {
                scratch[i] = previousBlock[i] ^ referenceBlock[i];
            }

            scratch.AsSpan().CopyTo(mixed);
            PermuteRows(mixed);
            for (var i = 0; i < BlockWords; i++)
            {
                var value = scratch[i] ^ mixed[i];
                target[i] ^= value;
            }
        }

        private static int[][] BuildIndices(Func<int, int, int> index)
            => [.. Enumerable.Range(0, 8).Select(group => Enumerable.Range(0, 16).Select(word => index(group, word)).ToArray())];

        private void PermuteRows(ulong[] block)
        {
            foreach (var indices in rows)
            {
                Round(block, indices);
            }

            foreach (var indices in columns)
            {
                Round(block, indices);
            }
        }

        private static void Round(ulong[] v, int[] i)
        {
            Mix(v, i[0], i[4], i[8], i[12]);
            Mix(v, i[1], i[5], i[9], i[13]);
            Mix(v, i[2], i[6], i[10], i[14]);
            Mix(v, i[3], i[7], i[11], i[15]);
            Mix(v, i[0], i[5], i[10], i[15]);
            Mix(v, i[1], i[6], i[11], i[12]);
            Mix(v, i[2], i[7], i[8], i[13]);
            Mix(v, i[3], i[4], i[9], i[14]);
        }

        private static void Mix(ulong[] v, int a, int b, int c, int d)
        {
            v[a] = v[a] + v[b] + (2UL * (uint)v[a] * (uint)v[b]);
            v[d] = BitOperations.RotateRight(v[d] ^ v[a], 32);
            v[c] = v[c] + v[d] + (2UL * (uint)v[c] * (uint)v[d]);
            v[b] = BitOperations.RotateRight(v[b] ^ v[c], 24);
            v[a] = v[a] + v[b] + (2UL * (uint)v[a] * (uint)v[b]);
            v[d] = BitOperations.RotateRight(v[d] ^ v[a], 16);
            v[c] = v[c] + v[d] + (2UL * (uint)v[c] * (uint)v[d]);
            v[b] = BitOperations.RotateRight(v[b] ^ v[c], 63);
        }
    }

    private static void Wipe(ulong[] buffer)
    {
        CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(buffer.AsSpan()));
        WipeObserver?.Invoke(buffer);
    }

    private static void Wipe(byte[] buffer)
    {
        CryptographicOperations.ZeroMemory(buffer);
        WipeObserver?.Invoke(buffer);
    }
}
