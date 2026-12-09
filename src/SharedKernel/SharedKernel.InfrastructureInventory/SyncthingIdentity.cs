namespace SharedKernel.InfrastructureInventory;

/// <summary>The pinned device identity and encrypted references to its native key pair.</summary>
/// <param name="DeviceId">The certificate-derived, checksummed device ID.</param>
/// <param name="Certificate">The base64-encoded native PEM certificate.</param>
/// <param name="PrivateKey">The base64-encoded native PEM private key.</param>
public sealed record SyncthingIdentity(string DeviceId, ServicePassword Certificate, ServicePassword PrivateKey);
