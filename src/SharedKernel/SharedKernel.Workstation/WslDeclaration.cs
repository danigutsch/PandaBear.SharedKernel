namespace SharedKernel.Workstation;

/// <summary>What a WSL distribution should have: keys of <c>/etc/wsl.conf</c>, limits of its journal, and conditions that a health check reports.</summary>
/// <param name="conf">The keys of <c>/etc/wsl.conf</c> by section, such as <c>boot</c> with <c>systemd</c>. Other keys are kept.</param>
/// <param name="journal">The limits of systemd-journald by the name of the setting, such as <c>SystemMaxUse</c>.</param>
/// <param name="health">The conditions of the health check.</param>
public sealed class WslDeclaration(
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? conf = null,
    IReadOnlyDictionary<string, string>? journal = null,
    WslHealthDeclaration? health = null)
{
    /// <summary>Gets the keys of <c>/etc/wsl.conf</c> by section.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Conf { get; } = conf ?? new Dictionary<string, IReadOnlyDictionary<string, string>>();

    /// <summary>Gets the limits of systemd-journald by the name of the setting.</summary>
    public IReadOnlyDictionary<string, string> Journal { get; } = journal ?? new Dictionary<string, string>();

    /// <summary>Gets the conditions of the health check, or <see langword="null"/>.</summary>
    public WslHealthDeclaration? Health { get; } = health;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => ConfProblem() ?? JournalProblem() ?? (Health?.Problem is { } problem ? $"health.{problem}" : null);

    private static bool IsName(string value) => DeclarationRules.IsName(value, "_");

    /// <summary>WSL reads <c>#</c> and <c>;</c> as the start of a comment, and a line break would start another key.</summary>
    private static bool IsValue(string? value) =>
        DeclarationRules.IsText(value) && value == value!.Trim() && !value.Contains('#', StringComparison.Ordinal) && !value.Contains(';', StringComparison.Ordinal);

    private string? ConfProblem()
    {
        foreach (var (section, keys) in Conf)
        {
            if (!IsName(section) || keys is null)
            {
                return "conf must have an object for each section, whose name has only ASCII letters, digits, and _.";
            }

            if (keys.FirstOrDefault(static pair => !IsName(pair.Key) || !IsValue(pair.Value)).Key is { } key)
            {
                return $"conf.{section}.{key} must be a name of ASCII letters, digits, and _ with a value without surrounding spaces, #, and ;.";
            }
        }

        var repeated = Conf.Keys.Concat(Conf.SelectMany(static section => section.Value.Keys.Select(key => $"{section.Key}.{key}")))
            .GroupBy(static name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(static names => names.Count() > 1);
        return repeated is null ? null : $"conf names {repeated.Key} more than once. WSL does not distinguish case.";
    }

    private string? JournalProblem() => Journal.FirstOrDefault(static limit => !JournalLimits.IsValid(limit.Key, limit.Value)).Key is { } key
        ? $"journal.{key} must be a limit of journald.conf with a positive value in the form that systemd documents, such as SystemMaxUse with 1G."
        : null;
}
