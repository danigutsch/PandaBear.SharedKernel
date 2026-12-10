namespace SharedKernel.Inventory.Tool;

/// <summary>The identity-provider application that Vaultwarden's single sign-on is configured against.</summary>
/// <param name="Provider">The identity provider origin.</param>
/// <param name="Slug">The provider application slug; the issuer Vaultwarden is configured with is the provider's <c>/application/o/&lt;slug&gt;/</c>.</param>
internal sealed record VaultwardenSmokeSso(Uri Provider, string Slug);
