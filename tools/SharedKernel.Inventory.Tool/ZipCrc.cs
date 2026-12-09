namespace SharedKernel.Inventory.Tool;

/// <summary>Computes the CRC-32 that a ZIP archive records for each member, so that a member can be checked without trusting the library to do it.</summary>
internal static class ZipCrc
{
    private static readonly uint[] Table = Build();

    /// <summary>Continues a CRC-32 over more bytes.</summary>
    /// <param name="crc">The value so far, zero at the start.</param>
    /// <param name="bytes">The next bytes.</param>
    internal static uint Update(uint crc, ReadOnlySpan<byte> bytes)
    {
        var value = ~crc;
        foreach (var b in bytes)
        {
            value = Table[(value ^ b) & 0xFF] ^ (value >> 8);
        }

        return ~value;
    }

    private static uint[] Build()
    {
        var table = new uint[256];
        for (uint n = 0; n < table.Length; n++)
        {
            var c = n;
            for (var bit = 0; bit < 8; bit++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
