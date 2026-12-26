using System.Text.Json.Serialization;

namespace SharedKernel.Android;

/// <summary>What the package commands must leave alone. <see cref="PhoneConfiguration"/> creates only valid settings.</summary>
public sealed record PackageSettings
{
    /// <summary>Creates settings that <see cref="Problem"/> judges.</summary>
    [JsonConstructor]
    internal PackageSettings(IReadOnlyList<string>? @protected = null) => Protected = @protected ?? [];

    /// <summary>Gets the packages that are never removed or disabled, besides the ones that Android itself needs.</summary>
    public IReadOnlyList<string> Protected { get; }

    /// <summary>Gets the first problem, which starts with a property name, or <see langword="null"/>.</summary>
    internal string? Problem => Protected.All(AndroidNames.IsPackage) ? null : "protected must hold Android package names.";
}
