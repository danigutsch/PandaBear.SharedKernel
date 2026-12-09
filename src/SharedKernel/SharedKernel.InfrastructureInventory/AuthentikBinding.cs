namespace SharedKernel.InfrastructureInventory;

/// <summary>Maps a site-owned blueprint variable to a secret Aspire parameter.</summary>
/// <param name="Variable">The native AK_ environment variable.</param>
/// <param name="Password">Aspire parameter and SOPS selector.</param>
public sealed record AuthentikBinding(string Variable, ServicePassword Password);
