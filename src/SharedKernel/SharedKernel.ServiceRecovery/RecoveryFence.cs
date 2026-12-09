using System.Security.Cryptography;

namespace SharedKernel.ServiceRecovery;

/// <summary>Binds a stopped writer and inaccessible source database to the digest of the final encrypted archive.</summary>
internal static class RecoveryFence
{
    private const string Table = "service_recovery.fences";

    /// <summary>Detects any permanent source fence even if an operator has manually changed database accessibility.</summary>
    internal static async Task<bool> Exists(RecoveryInstance source, CancellationToken ct) =>
        await source.Docker.Boolean(source.Postgres, "postgres", $"SELECT to_regclass('{Table}') IS NOT NULL", ct).ConfigureAwait(false)
        && await source.Docker.Boolean(source.Postgres, "postgres", $"SELECT EXISTS (SELECT FROM {Table} WHERE database_name='{source.Database}')", ct).ConfigureAwait(false);

    /// <summary>Binds the final archive digest to the stopped source database.</summary>
    internal static async Task Record(RecoveryInstance source, string archive, CancellationToken ct)
    {
        var digest = await Digest(archive, ct).ConfigureAwait(false);
        await source.Docker.Sql(source.Postgres, "postgres", $"CREATE SCHEMA IF NOT EXISTS service_recovery; CREATE TABLE IF NOT EXISTS {Table} (database_name text PRIMARY KEY, digest text NOT NULL); "
            + $"INSERT INTO {Table} VALUES ('{source.Database}', '{digest}') ON CONFLICT (database_name) DO UPDATE SET digest = excluded.digest", ct).ConfigureAwait(false);
        await Verify(source, digest, ct).ConfigureAwait(false);
    }

    /// <summary>Hashes the encrypted archive without loading it into memory.</summary>
    internal static async Task<string> Digest(string archive, CancellationToken ct)
    {
        using var stream = File.OpenRead(archive);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false));
    }

    /// <summary>Checks the stopped writer, disabled database and exact final archive digest.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    internal static async Task Verify(RecoveryInstance source, string digest, CancellationToken ct)
    {
        if (await source.IsRunning(ct).ConfigureAwait(false) || await source.Protection(ct).ConfigureAwait(false) != "f"
            || await source.Docker.Sql(source.Postgres, "postgres", $"SELECT digest FROM {Table} WHERE database_name='{source.Database}'", ct).ConfigureAwait(false) != digest)
        {
            throw new RecoveryException("The original writer and database must be fenced against this exact archive.");
        }
    }
}
