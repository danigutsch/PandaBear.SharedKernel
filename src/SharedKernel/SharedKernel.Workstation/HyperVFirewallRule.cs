namespace SharedKernel.Workstation;

/// <summary>A Hyper-V firewall rule that allows incoming traffic to one port or range.</summary>
/// <param name="name">The unique name of the rule in the policy store.</param>
/// <param name="displayName">The display name that the rule gets.</param>
/// <param name="protocol"><c>TCP</c> or <c>UDP</c>.</param>
/// <param name="port">A port, or an ascending range such as <c>8000-8010</c>.</param>
/// <param name="acceptedDisplayNames">
/// Other display names under which an existing rule with this name and without an address scope is taken over and gets the declared scope.
/// </param>
/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
public sealed class HyperVFirewallRule(
    string name, string displayName, string protocol, string port, IReadOnlyList<string>? acceptedDisplayNames = null)
{
    /// <summary>Gets the unique name of the rule in the policy store.</summary>
    public string Name { get; } = name ?? throw new ArgumentNullException(nameof(name));

    /// <summary>Gets the display name that the rule gets.</summary>
    public string DisplayName { get; } = displayName ?? throw new ArgumentNullException(nameof(displayName));

    /// <summary>Gets the protocol.</summary>
    public string Protocol { get; } = protocol ?? throw new ArgumentNullException(nameof(protocol));

    /// <summary>Gets the port or the range.</summary>
    public string Port { get; } = port ?? throw new ArgumentNullException(nameof(port));

    /// <summary>Gets the other display names under which an existing rule is taken over.</summary>
    public IReadOnlyList<string> AcceptedDisplayNames { get; } = acceptedDisplayNames ?? [];

    /// <summary>Gets why the rule is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !DeclarationRules.IsName(Name, ".-_{}") => "name must be letters, digits, and the characters . - _ { }.",
        _ when !DeclarationRules.IsText(DisplayName) => "displayName must be visible text.",
        _ when Protocol is not ("TCP" or "UDP") => "protocol must be TCP or UDP.",
        _ when !DeclarationRules.IsPortRange(Port, '-') => "port must be a port or an ascending range, such as 443 or 8000-8010.",
        _ => DeclarationRules.Entries(AcceptedDisplayNames, "acceptedDisplayNames", "visible text", DeclarationRules.IsText),
    };
}
