namespace SharedKernel.Workstation;

/// <summary>
/// The keys that a drop-in file may set, and the form of their values. None of them names a program, an account, a path, an environment, or
/// another unit, so a drop-in file cannot make systemd run anything new.
/// </summary>
internal static class SystemdDropInKeys
{
    private static readonly Dictionary<string, Func<string, bool>> Resources = new(StringComparer.Ordinal)
    {
        ["CPUWeight"] = SystemdLimits.IsWeight,
        ["IOWeight"] = SystemdLimits.IsWeight,
        ["CPUQuota"] = SystemdLimits.IsQuota,
        ["MemoryHigh"] = SystemdLimits.IsMemory,
        ["MemoryMax"] = SystemdLimits.IsMemory,
        ["MemorySwapMax"] = SystemdLimits.IsSwap,
        ["TasksMax"] = SystemdLimits.IsTasks,
    };

    private static readonly Dictionary<string, Dictionary<string, Func<string, bool>>> Sections = new(StringComparer.Ordinal)
    {
        ["Unit"] = new(StringComparer.Ordinal)
        {
            ["StartLimitBurst"] = SystemdLimits.IsCount,
            ["StartLimitIntervalSec"] = SystemdLimits.IsDelay,
        },
        ["Mount"] = new(StringComparer.Ordinal)
        {
            ["Options"] = TmpfsOptions.AreSafe,
            ["TimeoutSec"] = SystemdLimits.IsTimeout,
        },
        ["Service"] = new(Resources, StringComparer.Ordinal)
        {
            ["LimitNOFILE"] = SystemdLimits.IsFiles,
            ["RestartSec"] = SystemdLimits.IsDelay,
            ["TimeoutStartSec"] = SystemdLimits.IsTimeout,
            ["TimeoutStopSec"] = SystemdLimits.IsTimeout,
        },
        ["Slice"] = Resources,
        ["Timer"] = new(StringComparer.Ordinal)
        {
            ["AccuracySec"] = SystemdLimits.IsDelay,
            ["Persistent"] = static value => value is "true" or "false",
            ["RandomizedDelaySec"] = SystemdLimits.IsDelay,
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
}
