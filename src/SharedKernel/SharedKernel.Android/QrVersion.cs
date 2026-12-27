namespace SharedKernel.Android;

/// <summary>The size of one QR code version and how level M divides its codewords into blocks.</summary>
internal readonly record struct QrVersion
{
    /// <summary>The highest version.</summary>
    public const int Highest = 40;

    /// <summary>Creates a version from 1 to 40.</summary>
    public QrVersion(int number) => Number = number;

    /// <summary>Gets the version, from 1 to 40.</summary>
    public int Number { get; }

    /// <summary>Gets the number of modules in a row.</summary>
    public int Size => 17 + (4 * Number);

    /// <summary>Gets the number of error correction codewords of each block.</summary>
    public int CorrectionLength => CorrectionLengths[Number - 1];

    /// <summary>Gets the number of blocks.</summary>
    public int BlockCount => BlockCounts[Number - 1];

    /// <summary>Gets the number of all codewords.</summary>
    public int CodewordCount => DataModules / 8;

    /// <summary>Gets the number of data codewords.</summary>
    public int DataLength => CodewordCount - (CorrectionLength * BlockCount);

    /// <summary>Gets the number of bits that count the bytes.</summary>
    public int CountBits => Number < 10 ? 8 : 16;

    // ISO/IEC 18004, the table of error correction characteristics, level M.
    private static ReadOnlySpan<byte> CorrectionLengths =>
    [
        10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26,
        26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28,
    ];

    private static ReadOnlySpan<byte> BlockCounts =>
    [
        1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16,
        17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49,
    ];

    /// <summary>Gets the number of modules that hold neither a pattern nor format or version information.</summary>
    private int DataModules
    {
        get
        {
            var modules = (((16 * Number) + 128) * Number) + 64;
            if (Number >= 2)
            {
                var alignments = (Number / 7) + 2;
                modules -= (((25 * alignments) - 10) * alignments) - 55;
            }

            return Number >= 7 ? modules - 36 : modules;
        }
    }

    /// <summary>Returns the smallest version that holds a number of bytes.</summary>
    public static QrVersion Smallest(int length) =>
        Enumerable.Range(1, Highest).Select(static number => new QrVersion(number)).First(version => 4 + version.CountBits + (8 * length) <= 8 * version.DataLength);
}
