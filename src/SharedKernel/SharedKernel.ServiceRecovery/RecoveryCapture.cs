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

        if (!await source.IsRunning(ct).ConfigureAwait(false) || await source.Protection(ct).ConfigureAwait(false) != "t" || await RecoveryFence.Exists(source, ct).ConfigureAwait(false))
        {
            throw new RecoveryException("Backup requires the original running writer and an accessible database.");
        }

        var blob = await source.Docker.ReadBlob(source.Forgejo, source.Deployment.Backup, token, ct).ConfigureAwait(false);
        var journal = await CaptureJournal.Begin(source, output, fence, ct).ConfigureAwait(false);
        using var recovery = new CancellationTokenSource();
        try
        {
            await source.Docker.Run(ct, "stop", source.Forgejo).ConfigureAwait(false);
            await Encrypt(journal, age, blob, ct).ConfigureAwait(false);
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

    private static async Task Encrypt(CaptureJournal journal, ProcessAgeTool age, string blob, CancellationToken ct)
    {
        var source = journal.Source;
        using var staging = PlaintextWorkspace.Open("capture", journal.Output);
        var artifacts = new CaptureArtifacts(journal);
        try
        {
            await artifacts.Collect(staging.DirectoryPath, ct).ConfigureAwait(false);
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
            await File.WriteAllTextAsync(Path.Join(staging.DirectoryPath, RecoveryBundle.Manifest), manifest.ToJsonString(), ct).ConfigureAwait(false);
            var archive = Path.Join(staging.DirectoryPath, "backup.tar");
            await RecoveryBundle.Pack(staging.DirectoryPath, archive, ct).ConfigureAwait(false);
            var encrypted = await age.EncryptFile(source.Deployment.Recipients, archive, journal.Pending, ct).ConfigureAwait(false);
            if (encrypted.IsFailure)
            {
                throw new RecoveryException("The configured public recipients could not encrypt the recovery bundle.");
            }
        }
        finally
        {
            await artifacts.Remove(CancellationToken.None).ConfigureAwait(false);
        }
    }
}
