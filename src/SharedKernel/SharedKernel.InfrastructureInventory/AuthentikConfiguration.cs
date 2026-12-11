namespace SharedKernel.InfrastructureInventory;

/// <summary>Site-owned native blueprints and credentials used to initialize the identity provider.</summary>
/// <param name="AdminEmail">Bootstrap operator email supplied to the blueprints.</param>
/// <param name="AdminUsername">The username of the operator account that owns the API token the tool signs in with; the site declares it, because the bootstrap default is only a default.</param>
/// <param name="SigningKey">Reference to the session signing key.</param>
/// <param name="Bindings">Named credential bindings used by the site blueprints.</param>
/// <param name="Blueprints">Exact approved bytes to load into both writers.</param>
/// <param name="Applications">OIDC clients whose discovery and authorization endpoints must answer.</param>
public sealed record AuthentikConfiguration(
    string AdminEmail,
    string AdminUsername,
    ServicePassword SigningKey,
    IReadOnlyList<AuthentikBinding> Bindings,
    IReadOnlyList<AuthentikBlueprint> Blueprints,
    IReadOnlyList<AuthentikApplication> Applications);
