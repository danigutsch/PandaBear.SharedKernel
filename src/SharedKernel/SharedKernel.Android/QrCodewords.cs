namespace SharedKernel.Android;

/// <summary>Turns bytes into the codewords of a QR code.</summary>
internal static class QrCodewords
{
    private const int ByteMode = 0b0100;

    /// <summary>Returns the data and error correction codewords in the order in which they are placed.</summary>
    public static byte[] Create(ReadOnlySpan<byte> content, QrVersion version) => Interleave(Data(content, version), version);

    private static byte[] Data(ReadOnlySpan<byte> content, QrVersion version)
    {
        var data = new byte[version.DataLength];
        var position = 0;
        Append(data, ref position, ByteMode, 4);
        Append(data, ref position, content.Length, version.CountBits);
        foreach (var value in content)
        {
            Append(data, ref position, value, 8);
        }

        // WHY: The mode and the count leave exactly four free bits in the last codeword. They are the terminator.
        var used = (position / 8) + 1;
        for (var index = used; index < data.Length; index++)
        {
            data[index] = (index - used) % 2 == 0 ? (byte)0xEC : (byte)0x11;
        }

        return data;
    }

    private static byte[] Interleave(byte[] data, QrVersion version)
    {
        var shortLength = data.Length / version.BlockCount;
        var firstLong = version.BlockCount - (data.Length % version.BlockCount);
        var blocks = new byte[version.BlockCount][];
        var start = 0;
        for (var block = 0; block < blocks.Length; block++)
        {
            var length = shortLength + (block >= firstLong ? 1 : 0);
            blocks[block] = data[start..(start + length)];
            start += length;
        }

        var corrections = blocks.Select(block => ReedSolomon.Correction(block, version.CorrectionLength)).ToArray();
        return
        [
            .. Enumerable.Range(0, shortLength + 1).SelectMany(index => blocks.Where(block => index < block.Length).Select(block => block[index])),
            .. Enumerable.Range(0, version.CorrectionLength).SelectMany(index => corrections.Select(correction => correction[index])),
        ];
    }

    private static void Append(byte[] data, ref int position, int value, int length)
    {
        for (var bit = length - 1; bit >= 0; bit--, position++)
        {
            data[position / 8] |= (byte)(((value >> bit) & 1) << (7 - (position % 8)));
        }
    }
}
