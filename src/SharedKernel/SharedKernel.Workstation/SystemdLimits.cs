using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// The form and the range of the limits in a drop-in file. The least values keep a unit able to start, and the largest delays keep it from
/// never running. They are no advice for a unit.
/// </summary>
internal static class SystemdLimits
{
    private const string Infinity = "infinity";
    private const decimal LeastPercent = 5;
    private const decimal LeastBytes = 16 * 1024 * 1024;
    private const decimal LeastTasks = 16;
    private const decimal LeastFiles = 256;
    private const decimal LeastInodes = 1024;

    /// <summary>The number of blocks of 4 KiB that hold <see cref="LeastBytes"/>.</summary>
    private const decimal LeastBlocks = 4096;

    private const decimal Second = 1000;
    private const decimal Day = 24 * 60 * 60 * Second;

    private static readonly (string Suffix, decimal Factor)[] Plain = [(string.Empty, 1)];
    private static readonly (string Suffix, decimal Factor)[] Percent = [("%", 1)];
    private static readonly (string Suffix, decimal Factor)[] Bytes =
        [(string.Empty, 1), ("K", 1024), ("M", 1024 * 1024), ("G", 1024 * 1024 * 1024), ("T", 1024m * 1024 * 1024 * 1024)];

    // WHY: systemd reads a number without a unit as seconds, which is easy to mistake for another unit.
    private static readonly (string Suffix, decimal Factor)[] Times =
        [("ms", 1), ("s", Second), ("min", 60 * Second), ("h", 60 * 60 * Second), ("d", Day)];

    /// <summary>Reports whether a value is a weight of <c>CPUWeight</c> or <c>IOWeight</c>.</summary>
    public static bool IsWeight(string value) => Quantity(value, Plain) is >= 1 and <= 10_000;

    /// <summary>Reports whether a value is a count of starts.</summary>
    public static bool IsCount(string value) => Quantity(value, Plain) is >= 1 and <= 999_999_999;

    /// <summary>Reports whether a value is a share of the processors, which can be more than one of them.</summary>
    public static bool IsQuota(string value) => Quantity(value, Percent) is >= LeastPercent and <= 999_999;

    /// <summary>Reports whether a value is enough memory.</summary>
    public static bool IsMemory(string value) => value == Infinity || IsShare(value) || Quantity(value, Bytes) >= LeastBytes;

    /// <summary>Reports whether a value is an amount of swap space, which can be none.</summary>
    public static bool IsSwap(string value) => value == Infinity || Quantity(value, Percent) is >= 1 and <= 100 || Quantity(value, Bytes) >= 0;

    /// <summary>Reports whether a value is enough tasks.</summary>
    public static bool IsTasks(string value) => value == Infinity || IsShare(value) || Quantity(value, Plain) >= LeastTasks;

    /// <summary>Reports whether a value is one number of open files, or a soft and a hard one of which the hard one is not less.</summary>
    public static bool IsFiles(string value) => value.Split(':') switch
    {
        [var both] => Files(both) >= LeastFiles,
        [var soft, var hard] => Files(soft) is { } least && least >= LeastFiles && Files(hard) >= least,
        _ => false,
    };

    /// <summary>Reports whether a value is a time that a unit may take. No limit is accepted.</summary>
    public static bool IsTimeout(string value) => value == Infinity || Quantity(value, Times) is >= Second and <= 365 * Day;

    /// <summary>Reports whether a value is a time that systemd may wait.</summary>
    public static bool IsDelay(string value) => Quantity(value, Times) <= Day;

    /// <summary>Reports whether a value is enough space for a tmpfs, whose suffixes can be lowercase.</summary>
    public static bool IsTmpfsSize(string value) => IsShare(value) || Quantity(value.ToUpperInvariant(), Bytes) >= LeastBytes;

    /// <summary>Reports whether a value is enough blocks for a tmpfs.</summary>
    public static bool IsTmpfsBlocks(string value) => Quantity(value.ToUpperInvariant(), Bytes) >= LeastBlocks;

    /// <summary>Reports whether a value is enough files for a tmpfs.</summary>
    public static bool IsTmpfsInodes(string value) => Quantity(value.ToUpperInvariant(), Bytes) >= LeastInodes;

    private static bool IsShare(string value) => Quantity(value, Percent) is >= LeastPercent and <= 100;

    private static decimal? Files(string value) => value == Infinity ? decimal.MaxValue : Quantity(value, Plain);

    /// <summary>Returns the number with its unit applied, or <see langword="null"/> for a value of another form.</summary>
    private static decimal? Quantity(string value, (string Suffix, decimal Factor)[] units)
    {
        foreach (var (suffix, factor) in units)
        {
            if (value.EndsWith(suffix, StringComparison.Ordinal) && IsNumber(value[..^suffix.Length]))
            {
                return factor * decimal.Parse(value[..^suffix.Length], NumberStyles.None, CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    private static bool IsNumber(string digits) => digits.Length is > 0 and <= 15 && digits.All(char.IsAsciiDigit) && (digits[0] != '0' || digits.Length == 1);
}
