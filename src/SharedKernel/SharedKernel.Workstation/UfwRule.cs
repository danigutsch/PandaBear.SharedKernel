namespace SharedKernel.Workstation;

/// <summary>A ufw rule for incoming traffic from anywhere.</summary>
/// <param name="port">The port or the range with its protocol, as <c>ufw status</c> prints it, such as <c>443/tcp</c> or <c>8000:8010/udp</c>.</param>
/// <param name="action">What ufw does with the traffic: <c>allow</c>, <c>limit</c>, <c>deny</c>, or <c>reject</c>.</param>
/// <param name="aliases">
/// Service names and ufw application profiles that mean the same port and protocol. An existing rule for one of them with the same action
/// counts as this rule, and one with another action conflicts with it.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="port"/> or <paramref name="action"/> is <see langword="null"/>.</exception>
public sealed class UfwRule(string port, string action, IReadOnlyList<string>? aliases = null)
{
    /// <summary>Gets the port or the range with its protocol.</summary>
    public string Port { get; } = port ?? throw new ArgumentNullException(nameof(port));

    /// <summary>Gets what ufw does with the traffic.</summary>
    public string Action { get; } = action ?? throw new ArgumentNullException(nameof(action));

    /// <summary>Gets the names that mean the same port and protocol.</summary>
    public IReadOnlyList<string> Aliases { get; } = aliases ?? [];

    /// <summary>Gets why the rule is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            var separator = Port.IndexOf('/', StringComparison.Ordinal);
            if (separator < 0 || Port[separator..] is not ("/tcp" or "/udp") || !DeclarationRules.IsPortRange(Port[..separator], ':'))
            {
                return "port must be a port or an ascending range with a protocol, such as 443/tcp or 8000:8010/udp.";
            }

            return Action is not ("allow" or "limit" or "deny" or "reject")
                ? "action must be allow, limit, deny, or reject."
                : DeclarationRules.Entries(
                    Aliases, "aliases", "the name of a service or an application profile", static alias => DeclarationRules.IsName(alias, ".-_"));
        }
    }

    /// <summary>Gets the port or the range without its protocol, which ufw prints for a rule of every protocol.</summary>
    internal string PortWithoutProtocol => Port[..^"/tcp".Length];

    /// <summary>Gets the protocol.</summary>
    internal string Protocol => Port[^"tcp".Length..];
}
