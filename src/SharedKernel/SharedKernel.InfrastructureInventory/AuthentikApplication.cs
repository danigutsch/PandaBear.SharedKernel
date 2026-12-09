namespace SharedKernel.InfrastructureInventory;

/// <summary>The expected confidential relying party from a declared blueprint.</summary>
/// <param name="Slug">Application identifier used by the issuer.</param>
/// <param name="ClientId">OIDC client identifier.</param>
/// <param name="RedirectUri">Exact HTTPS callback URI.</param>
public sealed record AuthentikApplication(string Slug, string ClientId, Uri RedirectUri);
