namespace SharedKernel.InfrastructureInventory;

/// <summary>A document archive with site-owned media, local search and database state, and an independently retained original receipt.</summary>
/// <param name="Id">Unique instance identifier.</param>
/// <param name="Host">Site host running the archive.</param>
/// <param name="StorageRoot">Local storage for the search index, PostgreSQL and Redis.</param>
/// <param name="Library">Site library for original documents, consumed inputs and exports.</param>
/// <param name="Http">Selected host network and published port.</param>
/// <param name="ExternalUrl">Public origin used by the browser and the protected API.</param>
/// <param name="Settings">Application initialization and consumer configuration.</param>
public sealed partial record PaperlessService(string Id, string Host, string StorageRoot, PaperlessLibrary Library, ServiceHttpEndpoint Http, Uri ExternalUrl, PaperlessSettings Settings)
    : InventoryService(Id, Host, StorageRoot)
{
    /// <inheritdoc />
    public override IReadOnlyList<ServicePassword> Credentials => Settings.OidcProviders is { } oidc
        ? [Settings.Owner.Password, Settings.SigningKey, Settings.DatabasePassword, oidc]
        : [Settings.Owner.Password, Settings.SigningKey, Settings.DatabasePassword];

    /// <summary>Native server and export format version qualified by the deployment provider.</summary>
    public const string NativeVersion = "3.4.2";
}
