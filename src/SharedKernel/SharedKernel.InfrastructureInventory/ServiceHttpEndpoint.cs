namespace SharedKernel.InfrastructureInventory;

/// <summary>Publishes an HTTP listener on a specific network address of a site host.</summary>
/// <param name="Network">The selected host network identifier.</param>
/// <param name="Port">The TCP port bound to that address.</param>
public sealed record ServiceHttpEndpoint(string Network, int Port);
