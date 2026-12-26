using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>
/// The options of a tmpfs that a drop-in file may set. The mount never gets programs that run as another account (<c>nosuid</c>) or devices
/// (<c>nodev</c>), and a directory that others can write to is sticky, so no account can exchange the files of another one.
/// </summary>
internal static partial class TmpfsOptions
{
    private static readonly string[] Required = ["nosuid", "nodev"];

    /// <summary>Reports whether every option is known and the required ones are present.</summary>
    public static bool AreSafe(string value)
    {
        var options = value.Split(',');
        return Required.All(required => options.Contains(required, StringComparer.Ordinal)) && options.All(static option => Option().IsMatch(option));
    }

    [GeneratedRegex(
        @"\A(?:nosuid|nodev|noexec|noatime|nodiratime|relatime|strictatime|lazytime|noswap|usrquota|x-systemd\.graceful-option=usrquota"
        + @"|size=(?:[1-9][0-9]{0,14}[kKmMgG]?|(?:[1-9][0-9]?|100)%)|nr_(?:inodes|blocks)=[1-9][0-9]{0,14}[kKmMgG]?|mode=(?:1[0-7]{3}|0?[0-7][0145][0145]))\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Option();
}
