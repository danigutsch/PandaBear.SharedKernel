using System.Text.Json.Nodes;
using SharedKernel.Secrets.Age;

namespace SharedKernel.ServiceRecovery;

/// <summary>Quiesces the Forgejo writer and captures the database, repository store and signing configuration together.</summary>
internal static class RecoveryCapture
{
    /// <summary>Creates a consistent encrypted archive and resumes or fences the original writer.</summary>
    /// <exception cref="IOException">The output file already exists or could not be created.</exception>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    internal static async Task Capture(RecoveryInstance source, ProcessAgeTool age, string output, string token, bool fence, CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(output))
        {
            throw new IOException("The archive requires an absolute file path.");
        }

        var interrupted = await CaptureJournal.Find(source, output, fence, ct).ConfigureAwait(false);
        if (interrupted is { Digest.Length: > 0 })
        {
            await interrupted.Publish(ct).ConfigureAwait(false);
            return;
        }

        if (interrupted is not null)
        {
            await interrupted.ResumeUnsealed(ct).ConfigureAwait(false);
            await source.WaitForBlob(token, ct).ConfigureAwait(false);
        }

        if (fence && File.Exists(output))
        {
            await RecoveryFence.Verify(source, await RecoveryFence.Digest(output, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            return;
        }

        if (File.Exists(output) || Directory.Exists(output))
        {
            throw new IOException("The archive requires a new file path.");
        }

        if (!await source.IsRunning(ct).ConfigureAwait(false) || await source.Protection(ct).ConfigureAwait(false) != "t")
        {
            throw new RecoveryException("Backup requires the original running writer and an accessible database.");
        }

        var blob = await source.Docker.ReadBlob(source.Forgejo, source.Deployment.Backup, token, ct).ConfigureAwait(false);
        var journal = await CaptureJournal.Begin(source, output, fence, ct).ConfigureAwait(false);
        using var recovery = new CancellationTokenSource();
        try
        {
            await source.Docker.Run(ct, "stop", source.Forgejo).ConfigureAwait(false);
            await Encrypt(source, age, journal.Pending, blob, ct).ConfigureAwait(false);
            journal = await journal.Seal(ct).ConfigureAwait(false);
            await journal.Publish(ct).ConfigureAwait(false);
        }
        catch
        {
            recovery.CancelAfter(TimeSpan.FromMinutes(2));
            if (await CaptureJournal.Find(source, output, fence, recovery.Token).ConfigureAwait(false) is { Digest.Length: 0 } unsealed)
            {
                await unsealed.ResumeUnsealed(recovery.Token).ConfigureAwait(false);
            }

            throw;
        }
    }

    private static async Task Encrypt(RecoveryInstance source, ProcessAgeTool age, string pending, string blob, CancellationToken ct)
    {
        var staging = Directory.CreateTempSubdirectory("service-backup-");
        try
        {
            await Dump(source, staging.FullName, ct).ConfigureAwait(false);
            await Files(source, staging.FullName, ct).ConfigureAwait(false);
            var manifest = new JsonObject
            {
                ["version"] = 1,
                ["sourceProject"] = source.Deployment.Project,
                ["sourceService"] = source.Deployment.Forgejo.Id,
                ["sourceCluster"] = source.Cluster,
                ["repository"] = source.Deployment.Backup.Repository,
                ["path"] = source.Deployment.Backup.Path,
                ["blob"] = blob
            };
            await File.WriteAllTextAsync(Path.Join(staging.FullName, RecoveryBundle.Manifest), manifest.ToJsonString(), ct).ConfigureAwait(false);
            var archive = Path.Join(staging.FullName, "backup.tar");
            await RecoveryBundle.Pack(staging.FullName, archive, ct).ConfigureAwait(false);
            var encrypted = await age.EncryptFile(source.Deployment.Recipients, archive, pending, ct).ConfigureAwait(false);
            if (encrypted.IsFailure)
            {
                throw new RecoveryException("The configured public recipients could not encrypt the recovery bundle.");
            }
        }
        finally
        {
            staging.Delete(recursive: true);
        }
    }

    private static async Task Dump(RecoveryInstance source, string staging, CancellationToken ct)
    {
        var remote = "/tmp/recovery-" + Guid.NewGuid().ToString("N") + ".dump";
        try
        {
            await source.Docker.Run(ct, "exec", source.Postgres, "sh", "-c", "export PGPASSWORD=\"$POSTGRES_PASSWORD\"; exec pg_dump -w -U postgres -Fc -f \"$1\" --dbname=\"$2\"",
                "recovery", remote, source.Database).ConfigureAwait(false);
            await source.Docker.Run(ct, "cp", source.Postgres + ":" + remote, Path.Join(staging, RecoveryBundle.Database)).ConfigureAwait(false);
        }
        finally
        {
            await source.Docker.Run(CancellationToken.None, "exec", source.Postgres, "rm", "-f", remote).ConfigureAwait(false);
        }
    }

    private static async Task Files(RecoveryInstance source, string staging, CancellationToken ct)
    {
        var helper = await source.Docker.Run(ct, "create", "--network", "none", "--user", "0", "--volumes-from", source.Forgejo + ":ro", "--entrypoint", "sh", source.Image,
            "-ec", "tar -cpf /tmp/data.tar -C /var/lib/gitea . && tar -cpf /tmp/config.tar -C /etc/gitea .").ConfigureAwait(false);
        try
        {
            await source.Docker.Run(ct, "start", "--attach", helper).ConfigureAwait(false);
            foreach (var member in new[] { RecoveryBundle.Data, RecoveryBundle.Config })
            {
                await source.Docker.Run(ct, "cp", helper + ":/tmp/" + member, Path.Join(staging, member)).ConfigureAwait(false);
            }
        }
        finally
        {
            await source.Docker.Run(CancellationToken.None, "rm", "--force", helper).ConfigureAwait(false);
        }
    }
}
