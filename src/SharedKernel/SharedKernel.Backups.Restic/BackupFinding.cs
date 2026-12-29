namespace SharedKernel.Backups.Restic;

/// <summary>One line of a report. It holds no secret and no content of a file.</summary>
/// <param name="Name">The name of the source or machine, the path of the restored file, or the platform and the name of an entry of the catalog.</param>
/// <param name="Verdict">What the check found.</param>
/// <param name="Message">The explanation.</param>
/// <param name="Details">
/// What <see cref="BackupCheckOptions.IncludesDetails"/> asks for, or <see langword="null"/>. The paths are text from the server, so escape each
/// detail before it is written to a terminal.
/// </param>
public sealed record BackupFinding(string Name, BackupVerdict Verdict, string Message, IReadOnlyList<string>? Details = null);
