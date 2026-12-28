namespace SharedKernel.Workstation;

/// <summary>The local network that the host reaches on its own link, also when an overlay network has a route for the same prefix.</summary>
/// <param name="prefixFile">
/// The file below the home directory that holds the prefix of the local network, such as <c>192.168.7.0/24</c>, on one line. The prefix is private,
/// so it is not in the declaration.
/// </param>
/// <param name="overlayTable">The number of the routing table that the overlay network fills.</param>
/// <param name="overlayDevice">The network interface of the overlay network.</param>
/// <param name="priority">The priority of the routing rule, which must come before the rule of the overlay table.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class LanRouteDeclaration(string prefixFile, int overlayTable, string overlayDevice, int priority)
{
    // WHY: The kernel evaluates the rule of its main table at 32766 and that of the local table at 0.
    private const int LastPriority = 32765;

    /// <summary>Gets the file below the home directory that holds the prefix of the local network.</summary>
    public string PrefixFile { get; } = prefixFile ?? throw new ArgumentNullException(nameof(prefixFile));

    /// <summary>Gets the number of the routing table that the overlay network fills.</summary>
    public int OverlayTable { get; } = overlayTable;

    /// <summary>Gets the network interface of the overlay network.</summary>
    public string OverlayDevice { get; } = overlayDevice ?? throw new ArgumentNullException(nameof(overlayDevice));

    /// <summary>Gets the priority of the routing rule.</summary>
    public int Priority { get; } = priority;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !DeclarationRules.IsRelativePath(PrefixFile) || PrefixFile.Contains('\\', StringComparison.Ordinal) =>
            "prefixFile must be a path below the home directory with / separators and without empty, . or .. segments.",
        _ when OverlayTable is < 1 or 253 or 254 or 255 => "overlayTable must be the number of a routing table, and not 253, 254, or 255, which belong to the system.",
        _ when !IsDevice(OverlayDevice) => "overlayDevice must be the name of a network interface.",
        _ when Priority is < 1 or > LastPriority => "priority must be from 1 to 32765.",
        _ => null,
    };

    /// <summary>Reports whether a value is a name of a network interface that no program can read as an option or a pattern.</summary>
    internal static bool IsDevice(string value) => value.Length <= 15 && value is not ("." or "..") && DeclarationRules.IsName(value, ".-_");
}
