namespace SharedKernel.Android;

/// <summary>The eight mask patterns, and the penalty score that chooses one.</summary>
internal static class QrMask
{
    /// <summary>The number of patterns.</summary>
    public const int Count = 8;

    private const int RunPenalty = 3;
    private const int BoxPenalty = 3;
    private const int FinderPenalty = 40;
    private const int BalancePenalty = 10;

    // A finder pattern in one line, with four light modules after or before it.
    private const int FinderThenLight = 0b10111010000;
    private const int LightThenFinder = 0b00001011101;
    private const int FinderLength = 11;

    /// <summary>Reports whether a pattern inverts a data module.</summary>
    public static bool Inverts(int mask, int row, int column) => mask switch
    {
        0 => (row + column) % 2 == 0,
        1 => row % 2 == 0,
        2 => column % 3 == 0,
        3 => (row + column) % 3 == 0,
        4 => ((row / 2) + (column / 3)) % 2 == 0,
        5 => (row * column % 2) + (row * column % 3) == 0,
        6 => ((row * column % 2) + (row * column % 3)) % 2 == 0,
        _ => (((row + column) % 2) + (row * column % 3)) % 2 == 0,
    };

    /// <summary>Returns the penalty of a finished code. The pattern with the lowest one is used.</summary>
    public static int Penalty(QrModules modules)
    {
        var penalty = 0;
        var dark = 0;
        for (var line = 0; line < modules.Size; line++)
        {
            var fixedLine = line;
            penalty += LinePenalty(modules.Size, index => modules[fixedLine, index]) + LinePenalty(modules.Size, index => modules[index, fixedLine]);
            for (var column = 0; column < modules.Size; column++)
            {
                dark += modules[line, column] ? 1 : 0;
                penalty += IsBox(modules, line, column) ? BoxPenalty : 0;
            }
        }

        var fivePercentStepsFromHalf = Math.Abs((dark * 20) - (modules.Size * modules.Size * 10)) / (modules.Size * modules.Size);
        return penalty + (fivePercentStepsFromHalf * BalancePenalty);
    }

    private static int LinePenalty(int size, Func<int, bool> isDark)
    {
        var penalty = 0;
        var run = 0;
        var recent = 0;
        var previous = false;
        for (var index = 0; index < size; index++)
        {
            var current = isDark(index);
            run = index > 0 && current == previous ? run + 1 : 1;
            previous = current;
            penalty += run switch
            {
                5 => RunPenalty,
                > 5 => 1,
                _ => 0,
            };
            recent = ((recent << 1) | (current ? 1 : 0)) & ((1 << FinderLength) - 1);
            if (index >= FinderLength - 1 && recent is FinderThenLight or LightThenFinder)
            {
                penalty += FinderPenalty;
            }
        }

        return penalty;
    }

    private static bool IsBox(QrModules modules, int row, int column) =>
        row + 1 < modules.Size && column + 1 < modules.Size
        && modules[row, column] == modules[row, column + 1]
        && modules[row, column] == modules[row + 1, column]
        && modules[row, column] == modules[row + 1, column + 1];
}
