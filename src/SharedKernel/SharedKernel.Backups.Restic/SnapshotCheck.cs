using System.Globalization;
using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic;

/// <summary>Checks the snapshots of one repository without a write to it.</summary>
/// <param name="host">The host.</param>
/// <param name="root">The repository root, which holds the files that restored files must equal.</param>
/// <param name="sources">The roots of all declared sources, which must not hold files that are kept.</param>
/// <param name="options">Whether a finding tells the paths of its snapshot.</param>
[SupportedOSPlatform("linux")]
internal sealed class SnapshotCheck(BackupHost host, string root, IReadOnlyList<string> sources, BackupCheckOptions options)
{
    private const int MissingRepository = 10;

    /// <summary>Checks the age of the latest snapshot.</summary>
    public async Task<IReadOnlyList<BackupFinding>> Check(PinnedRestic restic, BackupTarget target, CancellationToken cancellationToken)
    {
        var (finding, _) = await Inspect(restic, target, null, cancellationToken).ConfigureAwait(false);
        return [finding];
    }

    private async Task<(BackupFinding Finding, Snapshot? Snapshot)> Inspect(PinnedRestic restic, BackupTarget target, string? snapshotId, CancellationToken cancellationToken)
    {
        var output = await restic.Run(target.Credentials, ["snapshots", "--json"], cancellationToken).ConfigureAwait(false);
        if (output.ExitCode != 0)
        {
            return output.ExitCode == MissingRepository
                ? Found(BackupVerdict.Failed, "The server has no repository at the address.")
                : Found(BackupVerdict.Refused, string.Create(CultureInfo.InvariantCulture, $"restic could not read the repository and ended with exit code {output.ExitCode}."));
        }

        if (Snapshot.Latest(output.StandardOutput, target.Root, snapshotId) is not { } snapshot)
        {
            return Found(BackupVerdict.Failed, snapshotId is null ? "No snapshot holds the root of the backup." : "The requested snapshot does not exist or does not hold the root of the backup.");
        }

        var description = Describe(snapshot);
        var age = host.Time.GetUtcNow() - snapshot.Time;
        var (finding, usable) = snapshot switch
        {
            { IsProof: true } => Found(BackupVerdict.Failed, $"The repository holds only proof snapshots. {description}"),
            _ when age < TimeSpan.Zero => Found(BackupVerdict.Refused, $"The latest snapshot is from the future. {description}"),
            _ when age > TimeSpan.FromDays(target.MaxAgeDays) =>
                (new BackupFinding(target.Name, BackupVerdict.Failed, string.Create(CultureInfo.InvariantCulture, $"The snapshot is older than {target.MaxAgeDays} days. {description}")), snapshot),
            _ => (new BackupFinding(target.Name, BackupVerdict.Passed, $"The snapshot is current. {description}"), snapshot),
        };
        return (options.IncludesDetails ? finding with { Details = [.. snapshot.Paths.Select(static path => $"path: {path}")] } : finding, usable);

        (BackupFinding Finding, Snapshot? Snapshot) Found(BackupVerdict verdict, string message) => (new BackupFinding(target.Name, verdict, message), null);
    }

    private static string Describe(Snapshot snapshot) =>
        string.Create(CultureInfo.InvariantCulture, $"Snapshot {snapshot.Id} of {snapshot.Time:O}.");

    /// <summary>Restores files of a snapshot into a private directory, compares them, and removes the directory unless it is to be kept.</summary>
    public async Task<IReadOnlyList<BackupFinding>> Prove(
        PinnedRestic restic,
        BackupTarget target,
        IReadOnlyList<RestoreProofDeclaration> proofs,
        string? snapshotId,
        RestoreOutput restoreOutput,
        CancellationToken cancellationToken)
    {
        if (snapshotId is not null && !BackupRules.IsSha256(snapshotId))
        {
            return [new BackupFinding(target.Name, BackupVerdict.Refused, "The snapshot must be a full ID of 64 hexadecimal digits.")];
        }

        if (restoreOutput is { Target: not null, KeepsTemporaryFiles: true })
        {
            return [new BackupFinding(target.Name, BackupVerdict.Refused, "A target is always kept, so it cannot be combined with keeping the temporary files.")];
        }

        var (finding, snapshot) = await Inspect(restic, target, snapshotId, cancellationToken).ConfigureAwait(false);
        if (snapshot is null)
        {
            return [finding];
        }

        using var destination = RestoreDestination.Create(restoreOutput, host.TemporaryDirectory, host.Home, root, sources);
        if (destination.IsKept && restoreOutput.OnKept is { } report)
        {
            // WHY: The path must be known also when the restore fails or the process is stopped.
            await report(destination.Path).ConfigureAwait(false);
        }

        var output = await restic.Run(
            target.Credentials, RestoreProof.Arguments(snapshot.Id, target.Root!, destination.Path, proofs), cancellationToken).ConfigureAwait(false);
        if (output.ExitCode != 0)
        {
            return [finding, new BackupFinding(target.Name, BackupVerdict.Refused, string.Create(CultureInfo.InvariantCulture, $"The restore failed with exit code {output.ExitCode}."))];
        }

        List<BackupFinding> findings = [finding];
        foreach (var proof in proofs)
        {
            try
            {
                findings.Add(await RestoreProof.Check(destination.Path, root, proof, host, cancellationToken).ConfigureAwait(false));
            }
            catch (OperationCanceledException) when (IsCanceledAfterRefusal())
            {
                // WHY: The findings so far are returned below.
            }

            if (IsCanceledAfterRefusal())
            {
                // WHY: A refusal can name a copy of a restored file that was not removed, and an exception would lose its path.
                findings.Add(new BackupFinding(target.Name, BackupVerdict.Refused, "The proof was canceled."));
                break;
            }
        }

        return findings;

        bool IsCanceledAfterRefusal() => cancellationToken.IsCancellationRequested && findings.Any(static item => item.Verdict == BackupVerdict.Refused);
    }
}
