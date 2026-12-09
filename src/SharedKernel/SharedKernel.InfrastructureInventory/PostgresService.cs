namespace SharedKernel.InfrastructureInventory;

/// <summary>A PostgreSQL database server and the application database it owns.</summary>
/// <param name="Id">Unique service identifier.</param>
/// <param name="Host">Site host identifier.</param>
/// <param name="StorageRoot">Database storage directory.</param>
/// <param name="DatabaseName">The application database name.</param>
/// <param name="PasswordParameter">The name of a secret Aspire parameter supplied by the operator.</param>
/// <param name="PasswordSecret">Declared SOPS file and selector for the database credential.</param>
public sealed record PostgresService(string Id, string Host, string StorageRoot, string DatabaseName, string PasswordParameter, string PasswordSecret)
    : InventoryService(Id, Host, StorageRoot)
{
    /// <inheritdoc />
    public override IReadOnlyList<ServicePassword> Credentials => [new(PasswordParameter, PasswordSecret)];

    /// <summary>Gets the variable the Compose publisher uses for the password parameter.</summary>
    public string ComposePasswordVariable => PasswordParameter.Replace('-', '_').ToUpperInvariant();
}
