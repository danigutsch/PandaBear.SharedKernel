namespace SharedKernel.Inventory.Tool;

/// <summary>The OpenID Connect application whose confidential-client code exchange the recovery check performs.</summary>
/// <param name="Slug">The provider application slug.</param>
/// <param name="ClientId">The client id.</param>
/// <param name="SecretReference">The name of the environment variable that holds the client secret; the declaration never holds it.</param>
/// <param name="RedirectUri">The exact registered callback.</param>
internal sealed record RecoveryApplication(string Slug, string ClientId, string SecretReference, Uri RedirectUri);
