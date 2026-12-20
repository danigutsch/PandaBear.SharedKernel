using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>A PostgreSQL server that other declared services use.</summary>
internal sealed class DeployedPostgres(PostgresService database) : DeployedService(database.Id, database.StorageRoot, database.ExternalNetworks)
{
    /// <inheritdoc />
    public override string StorageKind => "postgres";

    /// <inheritdoc />
    public override string DatabaseName => database.DatabaseName;

    /// <inheritdoc />
    public override string? DatabaseProcess => Id;

    /// <inheritdoc />
    public override void Describe(string process, ServiceLayout layout) => layout.Write("/var/lib/postgresql", StorageRoot);

    /// <inheritdoc />
    public override async Task<Result> CheckInitialized(ServiceGuest guest, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database)], containers, token).ConfigureAwait(false);
}
