namespace SharedKernel.Backups.Restic;

/// <summary>An entry of <c>fleet.proofs</c>: the files that a restore proof checks for a machine.</summary>
/// <param name="Machine">The name of the machine in the inventory.</param>
/// <param name="Root">The absolute directory that the snapshot must hold. A Windows path such as <c>C:\Users\example</c> is allowed.</param>
/// <param name="Proofs">The files, relative to the root.</param>
public sealed record MachineProofsDeclaration(string Machine, string Root, IReadOnlyList<RestoreProofDeclaration> Proofs)
{
    /// <summary>Gets the first problem of the entry, or <see langword="null"/>.</summary>
    internal string? Problem => this switch
    {
        _ when !BackupRules.IsSegment(Machine) => "machine must have 1 to 128 letters, digits, or -_. characters.",
        _ when SnapshotPath.Archive(Root) is null => "root must be an absolute directory without * ? characters.",
        { Proofs.Count: 0 } => "proofs must have an entry.",
        _ => BackupRules.ProofsProblem(Proofs),
    };
}
