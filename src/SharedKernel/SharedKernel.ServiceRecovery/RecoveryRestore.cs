using SharedKernel.Secrets;
using SharedKernel.Secrets.Age;

namespace SharedKernel.ServiceRecovery;

/// <summary>Verifies the source fence and restores into a fresh target while retaining its pre-restore database.</summary>
internal static class RecoveryRestore
{
    /// <summary>Opens the operator-selected archive and installs it after validating the source fence.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    public static async Task Restore(RecoveryInstance source, RecoveryInstance target, ProcessAgeTool age, AgeIdentityRef identity, string archive, string token, CancellationToken ct)
    {
        var running = await target.IsRunning(ct).ConfigureAwait(false);
        if (source.Cluster == target.Cluster || await target.Protection(ct).ConfigureAwait(false) != "t")
        {
            throw new RecoveryException("Recovery requires an independent database cluster and a stopped target Forgejo.");
        }

        using var staging = PlaintextWorkspace.Open("restore-" + target.Cluster, archive);
        {
            var copy = Path.Join(staging.DirectoryPath, "archive.age");
            File.Copy(archive, copy);
            var digest = await RecoveryFence.Digest(copy, ct).ConfigureAwait(false);
            await RecoveryFence.Verify(source, digest, ct).ConfigureAwait(false);
            var unpacked = Path.Join(staging.DirectoryPath, "bundle.tar");
            var decryption = await age.DecryptFile(identity, copy, unpacked, ct).ConfigureAwait(false);
            if (decryption.IsFailure)
            {
                throw new RecoveryException("The independent recovery identity could not decrypt the selected archive.");
            }

            var manifest = await RecoveryBundle.Unpack(unpacked, staging.DirectoryPath, ct).ConfigureAwait(false);
            if ((int?)manifest["version"] != 1 || (string?)manifest["sourceCluster"] != source.Cluster || (string?)manifest["sourceProject"] != source.Deployment.Project
                || (string?)manifest["sourceService"] != source.Deployment.Forgejo.Id || (string?)manifest["repository"] != target.Deployment.Backup.Repository
                || (string?)manifest["path"] != target.Deployment.Backup.Path || (string?)manifest["blob"] is not { Length: > 0 } expected)
            {
                throw new RecoveryException("The archive and the source and target recovery policies do not match.");
            }

            var journal = await RestoreJournal.Find(target, digest, ct).ConfigureAwait(false);
            if (await HasReceipt(target, digest, ct).ConfigureAwait(false))
            {
                if (!running || await target.Docker.ReadBlob(target.Forgejo, target.Deployment.Backup, token, ct).ConfigureAwait(false) != expected)
                {
                    throw new RecoveryException("The previously completed restore did not pass protected readback.");
                }

                if (journal is not null)
                {
                    await Finish(journal, ct).ConfigureAwait(false);
                }

                return;
            }

            if (journal is not null)
            {
                await Undo(journal, ct).ConfigureAwait(false);
            }

            if (await target.IsRunning(ct).ConfigureAwait(false))
            {
                throw new RecoveryException("An independent target requires a stopped Forgejo and fresh application database.");
            }

            var occupied = await target.Docker.Sql(target.Postgres, target.Database, """
                SELECT EXISTS(SELECT FROM pg_namespace WHERE nspname NOT LIKE 'pg_%' AND nspname NOT IN ('information_schema', 'public'))
                    OR EXISTS(SELECT FROM pg_depend WHERE refclassid='pg_namespace'::regclass AND refobjid='public'::regnamespace)
                """, ct).ConfigureAwait(false);
            if (occupied != "f")
            {
                throw new RecoveryException("The target database already contains application objects.");
            }

            await Install(source, target, staging.DirectoryPath, digest, expected, token, ct).ConfigureAwait(false);
        }
    }

    private static async Task Install(RecoveryInstance source, RecoveryInstance target, string folder, string digest, string expected, string token, CancellationToken ct)
    {
        var journal = await RestoreJournal.Begin(target, digest, ct).ConfigureAwait(false);
        using var rollback = new CancellationTokenSource();
        try
        {
            var storage = await TargetStorage.Open(target, journal.Operation, ct).ConfigureAwait(false);
            await storage.Prepare(folder, journal.Operation, ct).ConfigureAwait(false);
            await target.Docker.Sql(target.Postgres, "postgres", "CREATE DATABASE " + journal.Staged + " TEMPLATE template0", ct).ConfigureAwait(false);
            await RestoreDatabase(target, journal.Staged, folder, ct).ConfigureAwait(false);
            await RecoveryFence.Verify(source, digest, ct).ConfigureAwait(false);
            await storage.Install(ct).ConfigureAwait(false);
            await journal.Swap(journal.Original, journal.Staged, ct).ConfigureAwait(false);
            await target.Docker.Run(ct, "start", target.Forgejo).ConfigureAwait(false);
            if (await target.WaitForBlob(token, ct).ConfigureAwait(false) != expected)
            {
                throw new RecoveryException("The independent private Git blob differs from the original.");
            }

            await RecoveryFence.Verify(source, digest, ct).ConfigureAwait(false);
            await target.Docker.Sql(target.Postgres, "postgres", "CREATE SCHEMA IF NOT EXISTS service_recovery; CREATE TABLE IF NOT EXISTS service_recovery.restores (database_name text PRIMARY KEY, digest text NOT NULL, original_name text NOT NULL); "
                + $"INSERT INTO service_recovery.restores VALUES ('{target.Database}', '{digest}', '{journal.Original}')", ct).ConfigureAwait(false);
        }
        catch
        {
            rollback.CancelAfter(TimeSpan.FromMinutes(3));
            if (!await HasReceipt(target, digest, rollback.Token).ConfigureAwait(false))
            {
                await Undo(journal, rollback.Token).ConfigureAwait(false);
            }

            throw;
        }

        await Finish(journal, ct).ConfigureAwait(false);
    }

    private static async Task<bool> HasReceipt(RecoveryInstance target, string digest, CancellationToken ct) =>
        await target.Docker.Boolean(target.Postgres, "postgres", "SELECT to_regclass('service_recovery.restores') IS NOT NULL", ct).ConfigureAwait(false)
        && await target.Docker.Boolean(target.Postgres, "postgres", $"SELECT EXISTS (SELECT FROM service_recovery.restores WHERE database_name='{target.Database}' AND digest='{digest}')", ct).ConfigureAwait(false);

    private static async Task Undo(RestoreJournal journal, CancellationToken ct)
    {
        var target = journal.Target;
        if (await journal.IsSwapped(ct).ConfigureAwait(false))
        {
            if (await target.IsRunning(ct).ConfigureAwait(false))
            {
                await target.Docker.Run(ct, "stop", target.Forgejo).ConfigureAwait(false);
            }

            await journal.Swap(journal.Staged, journal.Original, ct).ConfigureAwait(false);
        }
        else if (await target.IsRunning(ct).ConfigureAwait(false))
        {
            throw new RecoveryException("The target writer changed outside its recorded restore transaction.");
        }

        var storage = await TargetStorage.Open(target, journal.Operation, ct).ConfigureAwait(false);
        await storage.Rollback(ct).ConfigureAwait(false);
        await target.Docker.Sql(target.Postgres, "postgres", "DROP DATABASE IF EXISTS " + journal.Staged, ct).ConfigureAwait(false);
        await target.Docker.Run(ct, "exec", target.Postgres, "rm", "-f", "/tmp/" + journal.Staged + ".dump").ConfigureAwait(false);
        await storage.Cleanup().ConfigureAwait(false);
        await journal.Finish(ct).ConfigureAwait(false);
    }

    private static async Task Finish(RestoreJournal journal, CancellationToken ct)
    {
        var storage = await TargetStorage.Open(journal.Target, journal.Operation, ct).ConfigureAwait(false);
        await storage.Cleanup().ConfigureAwait(false);
        await journal.Finish(ct).ConfigureAwait(false);
    }

    private static async Task RestoreDatabase(RecoveryInstance target, string database, string folder, CancellationToken ct)
    {
        var remote = "/tmp/" + database + ".dump";
        try
        {
            await target.Docker.Run(ct, "cp", Path.Join(folder, RecoveryBundle.Database), target.Postgres + ":" + remote).ConfigureAwait(false);
            await target.Docker.Run(ct, "exec", target.Postgres, "sh", "-c", "export PGPASSWORD=\"$POSTGRES_PASSWORD\"; exec pg_restore -w -U postgres --single-transaction --exit-on-error --dbname=\"$1\" \"$2\"",
                "recovery", database, remote).ConfigureAwait(false);
        }
        finally
        {
            await target.Docker.Run(CancellationToken.None, "exec", target.Postgres, "rm", "-f", remote).ConfigureAwait(false);
        }
    }
}
