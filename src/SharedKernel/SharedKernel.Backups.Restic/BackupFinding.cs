namespace SharedKernel.Backups.Restic;

/// <summary>One line of a report. It holds no secret and no content of a file.</summary>
/// <param name="Name">The name of the source or machine, the path of the restored file, or the platform and the name of an entry of the catalog.</param>
/// <param name="Verdict">What the check found.</param>
/// <param name="Message">The explanation.</param>
public sealed record BackupFinding(string Name, BackupVerdict Verdict, string Message);
