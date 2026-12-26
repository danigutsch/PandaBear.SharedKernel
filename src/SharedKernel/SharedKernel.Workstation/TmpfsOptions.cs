using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>
/// The options of a tmpfs that a drop-in file may set. The mount never gets programs that run as another account (<c>nosuid</c>) or devices
/// (<c>nodev</c>), and a directory that others can write to is sticky, so no account can exchange the files of another one.
/// </summary>
internal static partial class TmpfsOptions
{
    private static readonly string[] Required = ["nosuid", "nodev"];

    private static readonly string[] Words =
    [
        .. Required, "noexec", "noatime", "nodiratime", "relatime", "strictatime", "lazytime", "noswap", "usrquota", "x-systemd.graceful-option=usrquota",
    ];

    /// <summary>Reports whether every option is known and given once, and the required ones are present.</summary>
    public static bool AreSafe(string value)
    {
        var options = value.Split(',');
        return Required.All(required => options.Contains(required, StringComparer.Ordinal))
            && options.All(IsOption)
            && options.DistinctBy(static option => option.Split('=')[0], StringComparer.Ordinal).Count() == options.Length;
    }

    private static bool IsOption(string option) => option.Split('=') switch
    {
        ["size", var size] => SystemdLimits.IsTmpfsSize(size),
        ["nr_blocks", var blocks] => SystemdLimits.IsTmpfsBlocks(blocks),
        ["nr_inodes", var inodes] => SystemdLimits.IsTmpfsInodes(inodes),
        ["mode", var mode] => Mode().IsMatch(mode),
        _ => Words.Contains(option, StringComparer.Ordinal),
    };

    [GeneratedRegex(@"\A(?:1[0-7]{3}|0?[0-7][0145][0145])\z", RegexOptions.CultureInvariant)]
    private static partial Regex Mode();
}
