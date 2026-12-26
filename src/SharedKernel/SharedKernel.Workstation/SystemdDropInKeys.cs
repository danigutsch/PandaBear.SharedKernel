using System.Text.RegularExpressions;

namespace SharedKernel.Workstation;

/// <summary>
/// The keys that a drop-in file may set, and the form of their values. None of them names a program, an account, a path, an environment, or
/// another unit, so a drop-in file cannot make systemd run anything new.
/// </summary>
internal static partial class SystemdDropInKeys
{
    private static readonly Dictionary<string, Func<string, bool>> Resources = new(StringComparer.Ordinal)
    {
        ["CPUWeight"] = Weight().IsMatch,
        ["IOWeight"] = Weight().IsMatch,
        ["CPUQuota"] = Quota().IsMatch,
        ["MemoryHigh"] = Amount().IsMatch,
        ["MemoryMax"] = Amount().IsMatch,
        ["MemorySwapMax"] = static value => value == "0" || Amount().IsMatch(value),
        ["TasksMax"] = Amount().IsMatch,
    };

    private static readonly Dictionary<string, Dictionary<string, Func<string, bool>>> Sections = new(StringComparer.Ordinal)
    {
        ["Unit"] = new(StringComparer.Ordinal)
        {
            ["StartLimitBurst"] = Count().IsMatch,
            ["StartLimitIntervalSec"] = Time().IsMatch,
        },
        ["Mount"] = new(StringComparer.Ordinal)
        {
            ["Options"] = TmpfsOptions.AreSafe,
            ["TimeoutSec"] = Time().IsMatch,
        },
        ["Service"] = new(Resources, StringComparer.Ordinal)
        {
            ["LimitNOFILE"] = FileLimit().IsMatch,
            ["RestartSec"] = Time().IsMatch,
            ["TimeoutStartSec"] = Time().IsMatch,
            ["TimeoutStopSec"] = Time().IsMatch,
        },
        ["Slice"] = Resources,
        ["Timer"] = new(StringComparer.Ordinal)
        {
            ["AccuracySec"] = Time().IsMatch,
            ["Persistent"] = static value => value is "true" or "false",
            ["RandomizedDelaySec"] = Time().IsMatch,
        },
    };

    /// <summary>Returns the section of a kind of unit besides <c>Unit</c>, or <see langword="null"/> for a kind that is not supported.</summary>
    /// <param name="unit">The name of the unit.</param>
    public static string? SectionOf(string unit) => unit.Split('.')[^1] switch
    {
        "mount" => "Mount",
        "service" => "Service",
        "slice" => "Slice",
        "timer" => "Timer",
        _ => null,
    };

    /// <summary>Returns what is wrong with a setting, as the end of a sentence that starts with its name, or <see langword="null"/>.</summary>
    public static string? Problem(string section, string key, string? value)
    {
        if (!Sections[section].TryGetValue(key, out var isValid))
        {
            return $"is not one of the keys that can be set: {string.Join(", ", Sections[section].Keys.Order(StringComparer.Ordinal))}.";
        }

        return value is not null && isValid(value) ? null : "has a value that is not accepted.";
    }

    [GeneratedRegex(@"\A(?:[1-9][0-9]{0,3}|10000)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Weight();

    [GeneratedRegex(@"\A[1-9][0-9]{0,5}%\z", RegexOptions.CultureInvariant)]
    private static partial Regex Quota();

    [GeneratedRegex(@"\A(?:infinity|[1-9][0-9]{0,14}[KMGT]?|(?:[1-9][0-9]?|100)%)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Amount();

    [GeneratedRegex(@"\A[1-9][0-9]{0,8}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Count();

    [GeneratedRegex(@"\A(?:infinity|[0-9]{1,9}(?:ms|s|min|h|d)?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Time();

    [GeneratedRegex(@"\A(?:infinity|[1-9][0-9]{0,8}(?::[1-9][0-9]{0,8})?)\z", RegexOptions.CultureInvariant)]
    private static partial Regex FileLimit();
}
