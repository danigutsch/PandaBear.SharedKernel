namespace SharedKernel.Backups.Restic;

/// <summary>The JSON shape of the file that tells the worker what to back up. The task names its SHA-256.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Restic">The installed restic.</param>
/// <param name="ResticSha256">The SHA-256 of restic.</param>
/// <param name="Repository">The HTTPS address of the repository.</param>
/// <param name="Account">The account on the REST server.</param>
/// <param name="CredentialFile">The file with the restic variables.</param>
/// <param name="Root">The directory to back up.</param>
/// <param name="Excludes">The patterns of what restic leaves out.</param>
/// <param name="ExcludeCloudFiles">Whether restic leaves out files that are only online.</param>
/// <param name="KeptLogs">How many logs of restic are kept, or <see langword="null"/> for 14.</param>
internal sealed record WindowsJobDocument(
    int Version, string Restic, string ResticSha256, string Repository, string Account, string CredentialFile, string Root, IReadOnlyList<string> Excludes, bool ExcludeCloudFiles = false, int? KeptLogs = null);
