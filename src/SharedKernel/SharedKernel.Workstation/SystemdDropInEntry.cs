namespace SharedKernel.Workstation;

/// <summary>A drop-in file of a unit of the system manager.</summary>
/// <param name="unit">The exact name of a mount, service, slice, or timer, such as <c>tmp.mount</c>.</param>
/// <param name="name">The name of the file, which ends with <c>.conf</c>. systemd reads the files of a unit in the order of their names.</param>
/// <param name="settings">
/// The values by section and key, such as <c>Mount</c> with <c>Options</c>. Only limits, times, and the options of a tmpfs are accepted, and no
/// key that names a program, an account, a path, or an environment.
/// </param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class SystemdDropInEntry(string unit, string name, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> settings)
{
    /// <summary>Gets the name of the unit.</summary>
    public string Unit { get; } = unit ?? throw new ArgumentNullException(nameof(unit));

    /// <summary>Gets the name of the file.</summary>
    public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>Gets the values by section and key.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Settings { get; } = settings ?? throw new ArgumentNullException(nameof(settings));

    /// <summary>Gets the absolute path of the file.</summary>
    internal string Path => $"/etc/systemd/system/{Unit}.d/{Name}";

    /// <summary>Gets why the entry is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (!IsUnit(Unit))
            {
                return "unit must be the exact name of a mount, service, slice, or timer.";
            }

            if (!Name.EndsWith(".conf", StringComparison.Ordinal) || Name[0] == '.' || !DeclarationRules.IsName(Name, "_.-"))
            {
                return "name must be a file name of ASCII letters, digits, and _.- that ends with .conf.";
            }

            return Settings.Count == 0 || Settings.Values.Any(static keys => keys is null || keys.Count == 0)
                ? "settings must have at least one key in each section."
                : Settings.Select(SectionProblem).FirstOrDefault(static problem => problem is not null);
        }
    }

    /// <summary>Gets whether the file sets the options of a mount, which must be a tmpfs then.</summary>
    internal bool HasMountOptions => Settings.TryGetValue("Mount", out var mount) && mount.ContainsKey("Options");

    /// <summary>Returns the lines of the file.</summary>
    internal string Text() => string.Concat(Settings.OrderBy(static section => section.Key, StringComparer.Ordinal).Select(static section =>
        $"[{section.Key}]\n" + string.Concat(section.Value.OrderBy(static setting => setting.Key, StringComparer.Ordinal).Select(static setting =>
            $"{setting.Key}={Escaped(setting.Key, setting.Value)}\n"))));

    // WHY: systemd expands specifiers in the options of a mount, but reads a single % in the percentages of the other keys.
    private static string Escaped(string key, string value) => key == "Options" ? value.Replace("%", "%%", StringComparison.Ordinal) : value;

    // WHY: A drop-in directory for a name that ends with - applies to every unit that starts with it, and one that ends with @ to every instance.
    private static bool IsUnit(string unit) =>
        SystemdDropInKeys.SectionOf(unit) is not null
        && unit.LastIndexOf('.', StringComparison.Ordinal) is > 0 and var end
        && unit[end - 1] is not ('-' or '@' or '.')
        && unit[0] != '.'
        && DeclarationRules.IsName(unit, "_.-@:");

    private string? SectionProblem(KeyValuePair<string, IReadOnlyDictionary<string, string>> section)
    {
        if (section.Key != "Unit" && section.Key != SystemdDropInKeys.SectionOf(Unit))
        {
            return $"settings.{section.Key} is not a section that can be set for {Unit}.";
        }

        return section.Value
            .Select(setting => SystemdDropInKeys.Problem(section.Key, setting.Key, setting.Value) is { } problem ? $"settings.{section.Key}.{setting.Key} {problem}" : null)
            .FirstOrDefault(static problem => problem is not null);
    }
}
