namespace SharedKernel.Android;

/// <summary>The modules of a QR code. The fixed patterns are drawn first, so that data and masks leave them alone.</summary>
internal sealed class QrModules
{
    private const int FormatGenerator = 0x537;
    private const int FormatMask = 0x5412;
    private const int VersionGenerator = 0x1F25;
    private const int TimingLine = 6;

    private readonly bool[] _dark;
    private readonly bool[] _fixed;

    /// <summary>Draws the patterns of a version.</summary>
    public QrModules(QrVersion version)
    {
        Size = version.Size;
        _dark = new bool[Size * Size];
        _fixed = new bool[Size * Size];
        for (var index = 0; index < Size; index++)
        {
            Fix(TimingLine, index, index % 2 == 0);
            Fix(index, TimingLine, index % 2 == 0);
        }

        DrawFinder(3, 3);
        DrawFinder(3, Size - 4);
        DrawFinder(Size - 4, 3);
        DrawAlignments(version.Number);
        DrawFormat(mask: 0);
        DrawVersion(version.Number);
    }

    private QrModules(QrModules other)
    {
        Size = other.Size;
        _dark = [.. other._dark];
        _fixed = other._fixed;
    }

    /// <summary>Gets the number of modules in a row.</summary>
    public int Size { get; }

    /// <summary>Gets a value indicating whether a module is dark.</summary>
    public bool this[int row, int column] => _dark[(row * Size) + column];

    /// <summary>Places the codewords. The few modules that remain in some versions stay light.</summary>
    public void PlaceData(byte[] codewords)
    {
        var bit = 0;
        foreach (var (row, column) in DataPositions().Take(codewords.Length * 8))
        {
            _dark[(row * Size) + column] = ((codewords[bit / 8] >> (7 - (bit % 8))) & 1) == 1;
            bit++;
        }
    }

    /// <summary>Returns a copy with a mask on the data modules and the format information of that mask.</summary>
    public QrModules WithMask(int mask)
    {
        QrModules masked = new(this);
        for (var row = 0; row < Size; row++)
        {
            for (var column = 0; column < Size; column++)
            {
                masked._dark[(row * Size) + column] ^= !IsFixed(row, column) && QrMask.Inverts(mask, row, column);
            }
        }

        masked.DrawFormat(mask);
        return masked;
    }

    /// <summary>Returns the remainder of a value, extended by check bits, after division by a generator.</summary>
    private static int Remainder(int value, int length, int generator)
    {
        var remainder = value;
        for (var bit = 0; bit < length; bit++)
        {
            remainder = (remainder << 1) ^ ((remainder >> (length - 1)) * generator);
        }

        return remainder;
    }

    private bool IsFixed(int row, int column) => _fixed[(row * Size) + column];

    /// <summary>Returns the data modules in the order in which bits are placed: upwards and downwards in pairs of columns from the right.</summary>
    private IEnumerable<(int Row, int Column)> DataPositions()
    {
        var isUpwards = true;
        for (var right = Size - 1; right > 0; right -= 2)
        {
            right -= right == TimingLine ? 1 : 0;
            for (var step = 0; step < Size; step++)
            {
                var row = isUpwards ? Size - 1 - step : step;
                for (var column = right; column > right - 2; column--)
                {
                    if (!IsFixed(row, column))
                    {
                        yield return (row, column);
                    }
                }
            }

            isUpwards = !isUpwards;
        }
    }

    private void DrawFinder(int centerRow, int centerColumn)
    {
        for (var row = Math.Max(0, centerRow - 4); row <= Math.Min(Size - 1, centerRow + 4); row++)
        {
            for (var column = Math.Max(0, centerColumn - 4); column <= Math.Min(Size - 1, centerColumn + 4); column++)
            {
                Fix(row, column, Math.Max(Math.Abs(row - centerRow), Math.Abs(column - centerColumn)) is not (2 or 4));
            }
        }
    }

    private void DrawAlignments(int version)
    {
        var centers = AlignmentCenters(version);
        foreach (var centerRow in centers)
        {
            foreach (var centerColumn in centers)
            {
                var isFinderCorner = (centerRow == TimingLine && (centerColumn == TimingLine || centerColumn == centers[^1]))
                    || (centerRow == centers[^1] && centerColumn == TimingLine);
                if (!isFinderCorner)
                {
                    DrawAlignment(centerRow, centerColumn);
                }
            }
        }
    }

    private void DrawAlignment(int centerRow, int centerColumn)
    {
        for (var row = -2; row <= 2; row++)
        {
            for (var column = -2; column <= 2; column++)
            {
                Fix(centerRow + row, centerColumn + column, Math.Max(Math.Abs(row), Math.Abs(column)) != 1);
            }
        }
    }

    /// <summary>Returns the centers in a line. They have equal distances, except the first one.</summary>
    private int[] AlignmentCenters(int version)
    {
        if (version == 1)
        {
            return [];
        }

        var count = (version / 7) + 2;

        // WHY: Version 32 is the only one whose distance in the standard does not follow the formula.
        var distance = version == 32 ? 26 : ((version * 4) + (count * 2) + 1) / ((count * 2) - 2) * 2;
        return [TimingLine, .. Enumerable.Range(0, count - 1).Select(index => Size - 7 - ((count - 2 - index) * distance))];
    }

    /// <summary>Draws the 15 bits of the format information twice: around the upper left finder pattern without the timing lines, and beside the two others. Level M has the indicator 00, so the data are the number of the mask.</summary>
    private void DrawFormat(int mask)
    {
        var bits = ((mask << 10) | Remainder(mask, 10, FormatGenerator)) ^ FormatMask;
        for (var bit = 0; bit < 15; bit++)
        {
            var isDark = ((bits >> bit) & 1) == 1;
            var (row, column) = bit switch
            {
                < 6 => (bit, 8),
                6 => (7, 8),
                7 => (8, 8),
                8 => (8, 7),
                _ => (8, 14 - bit),
            };
            Fix(row, column, isDark);
            Fix(bit < 8 ? 8 : Size - 15 + bit, bit < 8 ? Size - 1 - bit : 8, isDark);
        }

        Fix(Size - 8, 8, isDark: true);
    }

    /// <summary>Draws the 18 bits of the version information twice, from version 7.</summary>
    private void DrawVersion(int version)
    {
        if (version < 7)
        {
            return;
        }

        var bits = (version << 12) | Remainder(version, 12, VersionGenerator);
        for (var bit = 0; bit < 18; bit++)
        {
            var isDark = ((bits >> bit) & 1) == 1;
            Fix(bit / 3, Size - 11 + (bit % 3), isDark);
            Fix(Size - 11 + (bit % 3), bit / 3, isDark);
        }
    }

    private void Fix(int row, int column, bool isDark)
    {
        _dark[(row * Size) + column] = isDark;
        _fixed[(row * Size) + column] = true;
    }
}
