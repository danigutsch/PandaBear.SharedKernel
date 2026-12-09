using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.ServiceRecovery;

/// <summary>Records the controller's capture reservation until the writer resumes or the final archive is fenced.</summary>
/// <param name="Source">Original repository and PostgreSQL deployment.</param>
/// <param name="Output">Absolute ciphertext destination on the controller.</param>
/// <param name="Fence">Whether to leave the source stopped with database connections disabled.</param>
/// <param name="Operation">Unique transaction ID.</param>
/// <param name="Digest">Digest of the sealed ciphertext, or empty before encryption completes.</param>
internal sealed record CaptureJournal(RecoveryInstance Source, string Output, bool Fence, string Operation, string Digest)
{
    private const string Table = "service_recovery.captures";

    /// <summary>Gets the transaction's private destination beside the requested public ciphertext path.</summary>
    internal string Pending => Path.Join(Path.GetDirectoryName(Output), ".service-backup-" + Operation + ".age");

    /// <summary>Retrieves a pending capture for this exact operator-selected output and command.</summary>
    /// <exception cref="RecoveryException">The selected controller output or requested operation differs from the original capture.</exception>
    internal static async Task<CaptureJournal?> Find(RecoveryInstance source, string output, bool fence, CancellationToken ct)
    {
        if (!await source.Docker.Boolean(source.Postgres, "postgres", $"SELECT to_regclass('{Table}') IS NOT NULL", ct).ConfigureAwait(false))
        {
            return null;
        }

        var saved = await source.Docker.Sql(source.Postgres, "postgres",
            $"SELECT COALESCE((SELECT operation || ':' || archive_key || ':' || final::text || ':' || digest FROM {Table} WHERE database_name='{source.Database}'), 'absent')", ct).ConfigureAwait(false);
        if (saved == "absent")
        {
            return null;
        }

        var fields = saved.Split(':');
        if (fields.Length != 4 || !Guid.TryParseExact(fields[0], "N", out _) || fields[1] != ArchiveKey(output) || fields[2] != (fence ? "true" : "false")
            || (fields[3].Length != 0 && (fields[3].Length != 64 || !fields[3].All(char.IsAsciiHexDigitLower))))
        {
            throw new RecoveryException("An interrupted capture requires its original output path and operation.");
        }

        return new(source, output, fence, fields[0], fields[3]);
    }

    /// <summary>Records the original writer's running state before requesting its shutdown.</summary>
    internal static async Task<CaptureJournal> Begin(RecoveryInstance source, string output, bool fence, CancellationToken ct)
    {
        var journal = new CaptureJournal(source, output, fence, Guid.NewGuid().ToString("N"), "");
        await source.Docker.Sql(source.Postgres, "postgres", "CREATE SCHEMA IF NOT EXISTS service_recovery; "
            + $"CREATE TABLE IF NOT EXISTS {Table} (database_name text PRIMARY KEY, operation text NOT NULL, archive_key text NOT NULL, final boolean NOT NULL, digest text NOT NULL); "
            + $"INSERT INTO {Table} VALUES ('{source.Database}', '{journal.Operation}', '{ArchiveKey(output)}', {(fence ? "true" : "false")}, '')", ct).ConfigureAwait(false);
        return journal;
    }

    /// <summary>Records the digest before publishing the archive or disabling database connections.</summary>
    internal async Task<CaptureJournal> Seal(CancellationToken ct)
    {
        var digest = await RecoveryFence.Digest(Pending, ct).ConfigureAwait(false);
        await Source.Docker.Sql(Source.Postgres, "postgres", $"UPDATE {Table} SET digest='{digest}' WHERE database_name='{Source.Database}' AND operation='{Operation}'", ct).ConfigureAwait(false);
        return this with { Digest = digest };
    }

    /// <summary>Restores an interrupted unsealed source to its original running state.</summary>
    /// <exception cref="RecoveryException">The source database state changed outside the recorded transaction.</exception>
    internal async Task ResumeUnsealed(CancellationToken ct)
    {
        if (await Source.Protection(ct).ConfigureAwait(false) != "t")
        {
            throw new RecoveryException("The source connection policy changed outside the capture transaction.");
        }

        if (!await Source.IsRunning(ct).ConfigureAwait(false))
        {
            await Source.Docker.Run(ct, "start", Source.Forgejo).ConfigureAwait(false);
        }

        await new CaptureArtifacts(this).Remove(ct).ConfigureAwait(false);
        using var workspace = PlaintextWorkspace.Open("capture", Output);
        File.Delete(Pending);
        await Finish(ct).ConfigureAwait(false);
    }

    /// <summary>Finishes a sealed, possibly interrupted capture using the verified ciphertext on the original controller.</summary>
    /// <exception cref="RecoveryException">The sealed ciphertext is unavailable, the source writer resumed or the selected output differs.</exception>
    internal async Task Publish(CancellationToken ct)
    {
        var published = File.Exists(Output);
        var selected = published ? Output : Pending;
        if (!File.Exists(selected) || await RecoveryFence.Digest(selected, ct).ConfigureAwait(false) != Digest)
        {
            throw new RecoveryException("The sealed recovery ciphertext is missing or differs from the recorded digest.");
        }

        if (Fence)
        {
            if (await Source.IsRunning(ct).ConfigureAwait(false))
            {
                throw new RecoveryException("The original writer resumed after its final snapshot.");
            }

            await Source.SetConnections(false, ct).ConfigureAwait(false);
            await RecoveryFence.Record(Source, selected, ct).ConfigureAwait(false);
        }

        if (!published)
        {
            File.Move(Pending, Output);
        }

        if (!Fence && !await Source.IsRunning(ct).ConfigureAwait(false))
        {
            await Source.Docker.Run(ct, "start", Source.Forgejo).ConfigureAwait(false);
        }

        await Finish(ct).ConfigureAwait(false);
    }

    private async Task<string> Finish(CancellationToken ct) => await Source.Docker.Sql(Source.Postgres, "postgres",
        $"DELETE FROM {Table} WHERE database_name='{Source.Database}' AND operation='{Operation}'", ct).ConfigureAwait(false);

    private static string ArchiveKey(string output) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(output)));
}
