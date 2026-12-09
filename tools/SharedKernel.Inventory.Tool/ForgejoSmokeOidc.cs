namespace SharedKernel.Inventory.Tool;

/// <summary>The OpenID Connect sign-in that Forgejo offers, and the identity provider it depends on.</summary>
/// <param name="Provider">The identity provider origin.</param>
/// <param name="Slug">The provider application slug whose discovery document is proven.</param>
/// <param name="Source">The name of Forgejo's authentication source, which names the sign-in link and the callback.</param>
/// <param name="ClientId">The OAuth2 client id that Forgejo uses.</param>
/// <param name="SecretReference">The name of the environment variable that holds the client secret; the declaration never holds it.</param>
internal sealed record ForgejoSmokeOidc(Uri Provider, string Slug, string Source, string ClientId, string SecretReference);
