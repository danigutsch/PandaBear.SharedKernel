namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>sources</c>: a directory of the current machine that is backed up.</summary>
/// <param name="Name">The name of the source in the report and on the command line.</param>
/// <param name="EnvironmentFile">
/// The file with the restic variables of the repository, as an absolute path or below <c>~/</c>. It must have mode 0600 and belong to the account.
/// </param>
/// <param name="Root">The directory that the snapshot must hold, as an absolute path or below <c>~/</c>.</param>
/// <param name="MaxAgeDays">The largest age in days of the latest snapshot, or <see langword="null"/> for that of the configuration.</param>
/// <param name="Proofs">The files that a restore proof checks, relative to the root.</param>
public sealed record BackupSourceDeclaration(
    string Name, string EnvironmentFile, string Root, int? MaxAgeDays = null, IReadOnlyList<RestoreProofDeclaration>? Proofs = null)
{
    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !BackupRules.IsSegment(Name) => "name must have 1 to 128 letters, digits, or -_. characters.",
        _ when !BackupRules.IsHomePath(EnvironmentFile) => "environmentFile must be an absolute path or start with ~/.",
        _ when !BackupRules.IsHomePath(Root) || SnapshotPath.Archive(BackupRules.ResolveHome(Root, "/home")) is null =>
            "root must be a directory without * ? \\ : as an absolute path or below ~/.",
        { MaxAgeDays: < 1 or > BackupsConfiguration.MaxAgeLimit } => "maxAgeDays must be from 1 to 36500.",
        _ => BackupRules.ProofsProblem(Proofs),
    };
}
