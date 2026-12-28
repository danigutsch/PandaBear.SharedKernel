using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>sources</c>: a directory of the current machine that is backed up.</summary>
/// <param name="Name">The name of the source in the report and on the command line.</param>
/// <param name="EnvironmentFile">
/// The file with the restic variables of the repository, as an absolute path or below <c>~/</c>. It must have mode 0600 and belong to the account.
/// </param>
/// <param name="Root">The directory that the snapshot must hold, as an absolute path or below <c>~/</c>.</param>
/// <param name="MaxAgeDays">The largest age in days of the latest snapshot, or <see langword="null"/> for that of the configuration.</param>
/// <param name="Proofs">The files that a restore proof checks, relative to the root.</param>
/// <param name="ExcludeFile">
/// The file that the backup passes to restic as <c>--exclude-file</c>, relative to the repository root, or <see langword="null"/>. Only the check of the
/// catalog reads it, because this package does not make the backup of a source.
/// </param>
/// <param name="Home">
/// The home directory of the account that makes the backup, as an absolute path, or <see langword="null"/>. Only the check of the catalog uses it, for
/// <c>~</c> and <c>$HOME</c>, so that its result does not depend on who runs it.
/// </param>
public sealed record BackupSourceDeclaration(
    string Name,
    string EnvironmentFile,
    string Root,
    int? MaxAgeDays = null,
    IReadOnlyList<RestoreProofDeclaration>? Proofs = null,
    string? ExcludeFile = null,
    string? Home = null)
{
    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !BackupRules.IsSegment(Name) => "name must have 1 to 128 letters, digits, or -_. characters.",
        _ when !BackupRules.IsHomePath(EnvironmentFile) => "environmentFile must be an absolute path or start with ~/.",
        _ when !BackupRules.IsHomeEntry(Root) =>
            "root must be a directory without * ? \\ : as an absolute path or below ~/.",
        { MaxAgeDays: < 1 or > BackupsConfiguration.MaxAgeLimit } => "maxAgeDays must be from 1 to 36500.",
        { ExcludeFile: not null } when !RepositoryPath.IsValid(ExcludeFile) => "excludeFile must be a path relative to the repository root.",
        { Home: not null } when !BackupRules.IsLinuxPath(Home) => "home must be an absolute Linux path without * ? [ \\ : $ characters.",
        _ => BackupRules.ProofsProblem(Proofs),
    };
}
