namespace SharedKernel.ServiceRecovery;

/// <summary>Persists the identity of an unfinished installation in the target maintenance database.</summary>
/// <param name="Target">Independent target database and Forgejo deployment.</param>
/// <param name="Operation">Unique transaction ID.</param>
/// <param name="Digest">Digest of the final ciphertext.</param>
internal sealed record RestoreJournal(RecoveryInstance Target, string Operation, string Digest)
{
    private const string Table = "service_recovery.installations";

    /// <summary>Gets the transaction's fresh PostgreSQL staging database.</summary>
    internal string Staged => "restore_" + Operation;

    /// <summary>Gets the transaction's retained pre-restore database.</summary>
    internal string Original => "original_" + Operation;

    /// <summary>Finds any interrupted operation and binds it to the same final archive.</summary>
    /// <exception cref="RecoveryException">The operator selected a different archive or the operation identity is invalid.</exception>
    internal static async Task<RestoreJournal?> Find(RecoveryInstance target, string digest, CancellationToken ct)
    {
        if (!await target.Docker.Boolean(target.Postgres, "postgres", $"SELECT to_regclass('{Table}') IS NOT NULL", ct).ConfigureAwait(false))
        {
            return null;
        }

        var saved = await target.Docker.Sql(target.Postgres, "postgres", $"SELECT COALESCE((SELECT operation || ':' || digest FROM {Table} WHERE database_name='{target.Database}'), 'absent')", ct).ConfigureAwait(false);
        if (saved == "absent")
        {
            return null;
        }

        var fields = saved.Split(':');
        if (fields.Length != 2 || !Guid.TryParseExact(fields[0], "N", out _) || fields[1] != digest)
        {
            throw new RecoveryException("An interrupted installation requires its original archive and transaction identity.");
        }

        return new(target, fields[0], digest);
    }

    /// <summary>Records a new transaction before changing any target storage or application database.</summary>
    internal static async Task<RestoreJournal> Begin(RecoveryInstance target, string digest, CancellationToken ct)
    {
        var transaction = new RestoreJournal(target, Guid.NewGuid().ToString("N"), digest);
        await target.Docker.Sql(target.Postgres, "postgres", "CREATE SCHEMA IF NOT EXISTS service_recovery; "
            + $"CREATE TABLE IF NOT EXISTS {Table} (database_name text PRIMARY KEY, operation text NOT NULL, digest text NOT NULL); "
            + $"INSERT INTO {Table} VALUES ('{target.Database}', '{transaction.Operation}', '{digest}')", ct).ConfigureAwait(false);
        return transaction;
    }

    /// <summary>Checks which phase of the database swap is durably visible.</summary>
    internal async Task<bool> IsSwapped(CancellationToken ct) =>
        await Target.Docker.Boolean(Target.Postgres, "postgres", $"SELECT EXISTS (SELECT FROM pg_database WHERE datname='{Original}')", ct).ConfigureAwait(false);

    /// <summary>Commits two database renames in a single transaction.</summary>
    internal async Task<string> Swap(string outgoing, string incoming, CancellationToken ct) => await Target.Docker.Sql(Target.Postgres, "postgres",
        $"BEGIN; ALTER DATABASE {Target.Database} RENAME TO {outgoing}; ALTER DATABASE {incoming} RENAME TO {Target.Database}; COMMIT", ct).ConfigureAwait(false);

    /// <summary>Clears the durable journal after the original or verified restored deployment is intact.</summary>
    internal async Task<string> Finish(CancellationToken ct) => await Target.Docker.Sql(Target.Postgres, "postgres",
        $"DELETE FROM {Table} WHERE database_name='{Target.Database}' AND operation='{Operation}' AND digest='{Digest}'", ct).ConfigureAwait(false);
}
