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
        "the name of a unit, made of letters, digits, and the characters . - _ : @, and not a unit of Podman",
        static unit => DeclarationRules.IsName(unit, ".-_:@") && unit is not ("podman.socket" or "podman.service"));
}
