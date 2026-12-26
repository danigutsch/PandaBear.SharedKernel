namespace SharedKernel.Workstation;

/// <summary>The systemd user units that an account runs.</summary>
/// <param name="units">The units that are enabled and active, such as a timer or a service. Each is named once.</param>
/// <param name="reloadUnits">
/// The units that are only loaded from their current files, such as the service that a timer starts. They are never started or enabled.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="units"/> is <see langword="null"/>.</exception>
public sealed class UserUnitsDeclaration(IReadOnlyList<string> units, IReadOnlyList<string>? reloadUnits = null)
{
    private const string UnitName = "the name of a unit, made of letters, digits, and the characters . - _ : @";

    /// <summary>Gets the units that are enabled and active.</summary>
    public IReadOnlyList<string> Units { get; } = units ?? throw new ArgumentNullException(nameof(units));

    /// <summary>Gets the units that are only loaded from their current files.</summary>
    public IReadOnlyList<string> ReloadUnits { get; } = reloadUnits ?? [];

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem =>
        DeclarationRules.Entries(Units, "units", UnitName, IsUnit) ?? DeclarationRules.Entries(ReloadUnits, "reloadUnits", UnitName, IsUnit);

    private static bool IsUnit(string value) => DeclarationRules.IsName(value, ".-_:@");
}
