namespace SharedKernel.Android.Tests.Unit;

/// <summary>Reads the parts of a finished code that the standard fixes.</summary>
internal sealed class QrStructure(QrCode code)
{
    // WHY: Annex C of the standard lists these values for level M, by mask.
    private static readonly int[] Formats = [0x5412, 0x5125, 0x5E7C, 0x5B4B, 0x45F9, 0x40CE, 0x4F97, 0x4AA0];

    /// <summary>Gets the code.</summary>
    public QrCode Code => code;

    /// <summary>Gets the format information for the mask of the code.</summary>
    public int ExpectedFormat => Formats[code.Mask];

    /// <summary>Gets a value indicating whether three corners have a finder pattern.</summary>
    public bool HasFinderPatterns => IsFinder(0, 0) && IsFinder(0, code.Size - 7) && IsFinder(code.Size - 7, 0);

    /// <summary>Gets a value indicating whether both timing patterns alternate.</summary>
    public bool HasTimingPatterns => Enumerable.Range(8, code.Size - 16).All(index => code.IsDark(6, index) == (index % 2 == 0) && code.IsDark(index, 6) == (index % 2 == 0));

    /// <summary>Gets a value indicating whether the module that is always dark is dark.</summary>
    public bool IsDarkModuleSet => code.IsDark(code.Size - 8, 8);

    /// <summary>Gets both copies of the format information.</summary>
    public (int First, int Second) FormatCopies
    {
        get
        {
            (int Row, int Column)[] firstFromHighestBit = [(8, 0), (8, 1), (8, 2), (8, 3), (8, 4), (8, 5), (8, 7), (8, 8), (7, 8), (5, 8), (4, 8), (3, 8), (2, 8), (1, 8), (0, 8)];
            var second = Enumerable.Range(1, 7).Select(step => (code.Size - step, 8)).Concat(Enumerable.Range(0, 8).Select(step => (8, code.Size - 8 + step)));
            return (Bits(firstFromHighestBit), Bits(second));
        }
    }

    /// <summary>Undoes the interleaving, so that each block holds its data and correction codewords.</summary>
    public static List<byte>[] Blocks(byte[] codewords, QrVersion version)
    {
        var blocks = Enumerable.Range(0, version.BlockCount).Select(static _ => new List<byte>()).ToArray();
        var shortLength = version.DataLength / version.BlockCount;
        var firstLong = version.BlockCount - (version.DataLength % version.BlockCount);
        for (var index = 0; index < codewords.Length; index++)
        {
            var isLastOfLong = index >= shortLength * version.BlockCount && index < version.DataLength;
            var block = isLastOfLong ? firstLong + index - (shortLength * version.BlockCount)
                : index < version.DataLength ? index % version.BlockCount
                : (index - version.DataLength) % version.BlockCount;
            blocks[block].Add(codewords[index]);
        }

        return blocks;
    }

    /// <summary>Evaluates a block at each root of the generator. All results are zero for a valid block.</summary>
    public static IEnumerable<int> Syndromes(List<byte> block, int correctionLength)
    {
        var root = 1;
        for (var power = 0; power < correctionLength; power++)
        {
            var point = root;
            yield return block.Aggregate(0, (sum, codeword) => Multiply(sum, point) ^ codeword);
            root = Multiply(root, 2);
        }
    }

    private static int Multiply(int left, int right)
    {
        var product = 0;
        for (; right > 0; right >>= 1)
        {
            product ^= (right & 1) * left;
            left = (left << 1) ^ (left >= 0x80 ? 0x11D : 0);
        }

        return product;
    }

    private int Bits(IEnumerable<(int Row, int Column)> modules) => modules.Aggregate(0, (bits, module) => (bits << 1) | (code.IsDark(module.Row, module.Column) ? 1 : 0));

    private bool IsFinder(int top, int left) => Enumerable.Range(0, 49).All(index =>
    {
        var distance = Math.Max(Math.Abs((index / 7) - 3), Math.Abs((index % 7) - 3));
        return code.IsDark(top + (index / 7), left + (index % 7)) == (distance != 2);
    });
}
