namespace SharedKernel.InfrastructureInventory;

/// <summary>References an independently recorded SSH host key and an operator-selected login identity.</summary>
/// <param name="Network">Network on which the controller connects to this host.</param>
/// <param name="Port">SSH port as reached from the controller.</param>
/// <param name="User">Noninteractive Linux login account.</param>
/// <param name="KnownHostsFile">Dedicated site-relative known_hosts entry.</param>
/// <param name="IdentityEnvironment">Environment variable containing the controller's absolute login identity filename.</param>
public sealed record ManagementSsh(string Network, int Port, string User, string KnownHostsFile, string IdentityEnvironment);
