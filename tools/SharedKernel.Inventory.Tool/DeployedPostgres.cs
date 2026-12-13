using SharedKernel.InfrastructureInventory;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>A PostgreSQL server that other declared services use.</summary>
internal sealed class DeployedPostgres(PostgresService database) : DeployedService(database.Id, database.StorageRoot, database.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "postgres";

    /// <inheritdoc />
    internal override string DatabaseName => database.DatabaseName;

    /// <inheritdoc />
    internal override string? DatabaseProcess => Id;

    /// <inheritdoc />
    internal override void Describe(string process, ServiceLayout layout) => layout.Write("/var/lib/postgresql", StorageRoot);

    /// <inheritdoc />
    internal override async Task<Result> CheckInitialized(ServiceGuest guest, ServicePasswords passwords, IReadOnlyDictionary<string, string> containers, CancellationToken token)
        => await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database)], containers, token).ConfigureAwait(false);
}
