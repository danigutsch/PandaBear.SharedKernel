namespace SharedKernel.Workstation;

/// <summary>What the PowerShell bridge of <see cref="NetSecurityFirewall"/> does. A read uses the first three properties.</summary>
/// <param name="Operation"><c>Read</c>, <c>Create</c>, or <c>Scope</c>.</param>
/// <param name="Store">The policy store to read.</param>
/// <param name="Names">The names of the rules to read.</param>
/// <param name="Name">The name of the rule to write.</param>
/// <param name="DisplayName">The display name that the rule gets.</param>
/// <param name="Creator">The creator of the virtual machines.</param>
/// <param name="Direction">The direction of the traffic.</param>
/// <param name="Action">What the firewall does with the traffic.</param>
/// <param name="Enabled">Whether the rule is enabled.</param>
/// <param name="Profiles">The network profiles.</param>
/// <param name="RulePriority">The priority.</param>
/// <param name="Protocol">The protocol.</param>
/// <param name="Port">The port or the range.</param>
/// <param name="LocalAddresses">The addresses of the host.</param>
/// <param name="RemoteAddresses">The ranges of the peers.</param>
internal sealed record NetSecurityRequest(
    string Operation,
    string? Store = null,
    IReadOnlyList<string>? Names = null,
    string? Name = null,
    string? DisplayName = null,
    string? Creator = null,
    string? Direction = null,
    string? Action = null,
    string? Enabled = null,
    string? Profiles = null,
    int? RulePriority = null,
    string? Protocol = null,
    string? Port = null,
    IReadOnlyList<string>? LocalAddresses = null,
    IReadOnlyList<string>? RemoteAddresses = null);
