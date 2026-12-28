namespace SharedKernel.Secrets;

/// <summary>The declared credentials in <c>.config/sharedkernel-secrets-registry.json</c>.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Credentials">One entry per credential that the repository is supposed to hold.</param>
internal sealed record RegistryConfiguration(int Version, RegistryCredentialConfiguration[] Credentials);
