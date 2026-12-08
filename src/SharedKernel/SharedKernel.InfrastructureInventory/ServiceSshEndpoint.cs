namespace SharedKernel.InfrastructureInventory;

/// <summary>A Forgejo SSH port published on a site network and advertised to clients.</summary>
/// <param name="Network">Network supplying the bind address on the service host.</param>
/// <param name="Host">DNS name or IP address advertised to clients.</param>
/// <param name="Port">TCP port to publish and advertise.</param>
public sealed record ServiceSshEndpoint(string Network, string Host, int Port);
