namespace SharedKernel.Workstation;

/// <summary>The rootless Podman of a Linux account that offers its API at the socket of the account, which a client reaches through SSH.</summary>
/// <param name="forbiddenUnits">
/// Optional. The systemd user units that must neither run nor start by themselves, such as one that offers the socket on the network.
/// </param>
public sealed class EngineServerDeclaration(IReadOnlyList<string>? forbiddenUnits = null)
{
    /// <summary>Gets the units that must neither run nor start by themselves.</summary>
    public IReadOnlyList<string> ForbiddenUnits { get; } = forbiddenUnits ?? [];

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => DeclarationRules.Entries(
        ForbiddenUnits,
        "forbiddenUnits",
        "the full name of a unit with its suffix, such as .service, made of letters, digits, and the characters . - _ : @, and not a unit of Podman",
        static unit => DeclarationRules.IsName(unit, ".-_:@") && HasSuffix(unit) && unit is not ("podman.socket" or "podman.service"));

    // WHY: systemctl reads a name without a known suffix as that of a service, so podman would mean podman.service.
    private static bool HasSuffix(string unit) =>
        Path.GetFileNameWithoutExtension(unit).Length > 0
        && Path.GetExtension(unit) is ".service" or ".socket" or ".timer" or ".path" or ".target" or ".mount" or ".automount" or ".swap" or ".slice" or ".scope" or ".device";
}
